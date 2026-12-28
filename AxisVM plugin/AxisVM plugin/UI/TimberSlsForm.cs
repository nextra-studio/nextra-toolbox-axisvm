using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Report;
using Nextra.Ui;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// The Timber SLS Check window. Modeless: members are selected in AxisVM while it is open. Tabs: 1 Members,
    /// 2 Loads, 3 Deflection, 4 Vibration, 5 Results. Every input has a default, dropdowns offer presets and any
    /// value can be typed (custom).
    /// </summary>
    internal class TimberSlsForm : KitForm
    {
        private readonly TimberSlsBackend backend;
        private readonly TimberSlsSettings st;
        private List<ModelLoadCase> modelCases = new List<ModelLoadCase>();
        private List<ModelCombination> modelCombos = new List<ModelCombination>();
        private SlsRun run;

        private readonly KitTabs tabs = new KitTabs();

        // Members

        // Loads
        private readonly ComboBox sourceBox = new Picker { Width = Kit.S(330) };
        private readonly DataGridView caseGrid = new DataGridView();
        private readonly CheckedListBox comboList = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None };
        private readonly Label loadSummary = new Label { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };

        // Deflection
        private readonly ComboBox groupBox = new Picker { Width = Kit.S(120) };
        private readonly PropertyGrid groupGrid = KitGrid.Style(new PropertyGrid { Dock = DockStyle.Fill, HelpVisible = true });
        private readonly ComboBox presetBox = new Picker { Width = Kit.S(470) };
        private readonly DataGridView rowGrid = new DataGridView();
        private string shownGroup = "Floor";
        private bool rowsShown;   // the row grid holds a group's rows (so it may be committed)

        // Vibration
        private readonly PropertyGrid vibGrid = KitGrid.Style(new PropertyGrid { Dock = DockStyle.Fill, HelpVisible = true });
        private readonly TextBox vibHelp = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Kit.Paper, BorderStyle = BorderStyle.None };

        // Results
        private readonly ComboBox comboBox = new Picker { Width = Kit.S(330) };
        private readonly Segment radUc = new Segment("Utilisation") { Checked = true }, radDefl = new Segment("Deflection"), radVib = new Segment("Vibration");
        /// <summary>0 = the larger of both, 1 = deflection only, 2 = vibration only.</summary>
        private int Shows { get { return radDefl.Checked ? 1 : radVib.Checked ? 2 : 0; } }
        private readonly View3D view = new View3D(300) { Dock = DockStyle.Fill }, memberView = new View3D(300) { Dock = DockStyle.Fill };
        private readonly SlsDiagramView diagram = new SlsDiagramView { Dock = DockStyle.Fill };
        private readonly TextBox details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", Kit.S(12), GraphicsUnit.Pixel), BackColor = Kit.Paper, BorderStyle = BorderStyle.None };
        private readonly TextBox notes = new TextBox { Dock = DockStyle.Bottom, Height = Kit.S(44), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Kit.Film, ForeColor = Kit.Ink2 };
        private bool filling;
        private readonly SlsGuideView termsGuide = new SlsGuideView(SlsGuideView.GuideMode.Terms) { Dock = DockStyle.Fill };
        private readonly SlsGuideView typesGuide = new SlsGuideView(SlsGuideView.GuideMode.Types) { Dock = DockStyle.Fill };

        public TimberSlsForm(TimberSlsBackend backend)
            : base(ModelScene.Icon("TimberSls"), TimberSlsFunction.Title, "Deflection and floor vibration of timber members to EN 1995-1-1. Keep this window open while you select in AxisVM.", 0, 0)
        {
            this.backend = backend;
            st = backend.LoadSettings(); backend.Progress = text => { SetStatus(text + "..."); Update(); };
            Panel inside = new Panel { BackColor = Kit.Paper, Padding = new Padding(Kit.S(12), Kit.S(4), Kit.S(12), 0) };
            inside.Controls.Add(tabs);
            FillWith(inside, new Size(1280, 820));
            MinimumSize = new Size(Kit.S(980), Kit.S(640));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(60, 60);

            BuildMembersTab();
            BuildLoadsTab();
            BuildDeflectionTab();
            BuildVibrationTab();
            BuildResultsTab();
            BuildGuideTab();

            Ok.Text = "Run check"; Ok.Click += (s, e) => RunCheck();
            Cancel.Text = "Close"; Cancel.Click += (s, e) => Close();
            AcceptButton = null; CancelButton = null; // Enter and Esc belong to the tables here
            KitButton save = new KitButton("Save settings", Look.Quiet);
            save.Click += (s, e) => { Commit(); string err = backend.SaveSettings(st); SetStatus(err == null ? "Settings saved." : "Could not save: " + err); };
            AddFooterButton(save);

            // Spreadsheet-style editing (several cells at once, right-click, Ctrl+V / Ctrl+D / Delete) in every input table
            foreach (DataGridView g in new[] { caseGrid, rowGrid }) GridTools.Attach(g);
            ReloadLoads();
            FillMembers();
            ShowGroup("Floor");
            FormClosing += (s, e) => { backend.Progress = null; Commit(); backend.SaveSettings(st); backend.HideOverlay(); };
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private readonly List<KitButton> boardButtons = new List<KitButton>();
        /// <summary>Boards on the joists: the same settings for the deflections and the vibration, so the button stands in both tabs.</summary>
        private KitButton BoardsButton() { KitButton b = SmallButton("", (s, e) => ChooseBoards()); boardButtons.Add(b); TellBoards(); return b; }
        private void TellBoards() { foreach (KitButton b in boardButtons) b.Text = st.Deck.On ? "Boards on the joists: count" : "Boards on the joists..."; }
        private void ChooseBoards()
        {
            Commit(); List<DeckJoist> joists = backend.Joists(st); if (joists.Count == 0) { SetStatus("Put members into Floor or Roof first."); return; }
            using (PanelDeckForm f = new PanelDeckForm(st.Deck, joists, backend.Materials(), Fasteners.Load())) { if (f.ShowDialog(this) != DialogResult.OK || f.Deck == null) return; st.Deck = f.Deck; }
            TellBoards(); SetStatus(st.Deck.On ? "The next check counts the boards." : "The boards do not count."); 
        }

        private static KitButton SmallButton(string text, EventHandler click)
        {
            KitButton b = new KitButton(text, Look.Quiet) { Margin = new Padding(0, Kit.S(4), Kit.S(6), Kit.S(4)) };
            b.Click += click;
            return b;
        }

        private static void StyleGrid(DataGridView grid)
        {
            KitGrid.Style(grid);
            grid.Dock = DockStyle.Fill;
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.AllowUserToResizeRows = false;
        }

        private static TabPage Page(string text) { return new TabPage(text) { BackColor = Kit.Paper, Padding = new Padding(0, Kit.S(8), 0, 0) }; }

        /// <summary>A titled part of a tab: title, one line of explanation, then its controls (added docked, the filling one first).</summary>
        private static Panel Part(string title, string hint, params Control[] content)
        {
            Panel p = new Panel { Dock = DockStyle.Fill, BackColor = Kit.Paper, Padding = new Padding(Kit.S(8), Kit.S(4), Kit.S(8), Kit.S(4)) };
            p.Controls.AddRange(content);
            Stack head = new Stack { Dock = DockStyle.Top, Gap = Kit.S(2), Padding = new Padding(0, 0, 0, Kit.S(6)) };
            head.Put(new Words(title, Kit.Text(14f, true), Kit.Ink));
            if (!string.IsNullOrEmpty(hint)) head.Put(Words.Note(hint));
            p.Controls.Add(head);
            p.Resize += delegate { head.Height = head.FitHeight(Math.Max(1, p.ClientSize.Width - p.Padding.Horizontal)); };
            head.Height = head.FitHeight(Kit.S(400));
            return p;
        }

        private static SplitContainer Split(Orientation o, Control first, Control second, double share)
        {
            SplitContainer s = new SplitContainer { Dock = DockStyle.Fill, Orientation = o, BackColor = Kit.Line, SplitterWidth = Kit.S(4) };
            s.Panel1.BackColor = s.Panel2.BackColor = Kit.Paper;
            s.Panel1.Controls.Add(first); s.Panel2.Controls.Add(second);
            // the share is kept while the window is resized, until the user drags the bar
            bool own = false;
            s.MouseUp += delegate { own = true; };
            s.SizeChanged += delegate
            {
                int all = o == Orientation.Horizontal ? s.Height : s.Width;
                if (!own && all > Kit.S(120)) s.SplitterDistance = (int)(all * share);
            };
            return s;
        }

        private void SetStatus(string text) { Outcome = text; }

        private void Say(string headline, string text, Tone tone) { Kit.Say(this, ModelScene.Icon("TimberSls"), TimberSlsFunction.Title, headline, text, tone); }

        private static double ParseD(object v, double fallback)
        {
            double d;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return double.TryParse((s ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : fallback;
        }

        private static string F(double v, int dec) { return TimberSlsMath.Num(v, dec); }

        /// <summary>A light, opaque tint of a colour (grids do not draw transparent cell colours).</summary>
        private static Color Tint(Color c) { return Color.FromArgb(255 - (255 - c.R) * 35 / 100, 255 - (255 - c.G) * 35 / 100, 255 - (255 - c.B) * 35 / 100); }

        // ------------------------------------------------------------------
        // 1 Members
        // ------------------------------------------------------------------

        /// <summary>The beams of both groups as the check will take them, found again after every change of the lists.</summary>
        private List<SpanInfo> beams = new List<SpanInfo>(); private readonly List<string> beamNotes = new List<string>();
        private Dictionary<int, SpanResult> byLine = new Dictionary<int, SpanResult>();
        private LiveTable<SpanInfo> memberTable, vibTable;
        private readonly Label left = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 0, ForeColor = Kit.Ink2, Font = Kit.Text(12f, false), UseMnemonic = false };

        private SpanResult LastOf(SpanInfo s) { SpanResult r; return s.Lines.Count > 0 && byLine.TryGetValue(s.Lines[0], out r) ? r : null; }
        private static readonly string[] TypeNames = { "Auto", "Span", "Cantilever" };

        private void BuildMembersTab()
        {
            TabPage page = Page("1  Members"); FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            top.Controls.Add(SmallButton("Add selection as floor", (s, e) => AddSelection(true))); top.Controls.Add(SmallButton("Add selection as roof", (s, e) => AddSelection(false)));
            top.Controls.Add(SmallButton("Remove", (s, e) => { HashSet<int> gone = new HashSet<int>(memberTable.Chosen.SelectMany(b => b.Lines)); if (gone.Count == 0) { SetStatus("Choose beams in the table or in the 3D view first."); return; } st.FloorLines.RemoveAll(gone.Contains); st.RoofLines.RemoveAll(gone.Contains); foreach (int l in gone) st.LineTypes.Remove(l); FillMembers(); }));
            top.Controls.Add(SmallButton("Clear all", (s, e) => { st.FloorLines.Clear(); st.RoofLines.Clear(); FillMembers(); }));
            AxisButtons(top, () => memberTable, memberView, rows => Mark(rows));
            memberTable = new LiveTable<SpanInfo>(
                new LiveColumn<SpanInfo> { Name = "Beam", Header = "Beam", Weight = 90, Text = b => b.Label, Hint = "Lines in one row that carry as one beam" },
                new LiveColumn<SpanInfo> { Name = "Group", Header = "Group", Weight = 50, Text = b => b.Group, Choices = new[] { "Floor", "Roof" }, Put = (b, v) => { if (v == b.Group) return; HashSet<int> own = new HashSet<int>(b.Lines); st.FloorLines.RemoveAll(own.Contains); st.RoofLines.RemoveAll(own.Contains); (v == "Roof" ? st.RoofLines : st.FloorLines).AddRange(b.Lines); } },
                new LiveColumn<SpanInfo> { Name = "L", Header = "l [m]", Weight = 42, Text = b => F(b.Length, 3) }, new LiveColumn<SpanInfo> { Name = "Section", Header = "Section", Weight = 72, Text = b => b.Section }, new LiveColumn<SpanInfo> { Name = "Material", Header = "Material", Weight = 72, Text = b => b.Material },
                new LiveColumn<SpanInfo> { Name = "Type", Header = "Span type", Weight = 60, Choices = TypeNames, Text = b => st.TypeOf(b.Lines).ToString(), Own = b => b.Lines.Any(st.LineTypes.ContainsKey), Put = (b, v) => { SpanType t; if (!Enum.TryParse(v, out t)) return; foreach (int l in b.Lines) if (t == st.General.DefaultType) st.LineTypes.Remove(l); else st.LineTypes[l] = t; } },
                new LiveColumn<SpanInfo> { Name = "Kdef", Header = "kdef", Weight = 36, Text = b => b.KdefModel > 0 ? F(b.KdefModel, 2) : "-" }, new LiveColumn<SpanInfo> { Name = "SC", Header = "Service class", Weight = 44, Text = b => b.ServiceClass > 0 ? b.ServiceClass.ToString() : "-" },
                new LiveColumn<SpanInfo> { Name = "Last", Header = "Last check, use", Weight = 60, Text = b => { SpanResult r = LastOf(b); return r == null ? "" : r.Error != null ? "Error" : F(r.Uc, 2); }, Back = b => { SpanResult r = LastOf(b); return r == null || double.IsNaN(r.Uc) ? (Color?)null : Tint(SlsColours.Of(r.Uc)); } });
            memberTable.Edited += FillMembers; memberTable.Chose += () => Mark(memberTable.Chosen);
            memberView.Picked += id => Pick(id, memberView, memberTable, rows => Mark(rows));
            Panel membersBox = Part("Which beams are checked?", "Select beams or ribs in AxisVM and add them. Lines behind each other are one beam. Floor beams get floor limits and vibration, roof beams get roof limits. Ctrl + click takes more than one, in the table and in the 3D view.", memberTable, left, top);
            PropertyGrid pg = KitGrid.Style(new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = st.General, HelpVisible = true }); pg.PropertyValueChanged += (s, e) => FillMembers();
            page.Controls.Add(Split(Orientation.Vertical, membersBox, Split(Orientation.Horizontal, memberView, Part("How are they measured?", null, pg), 0.52), 0.58)); tabs.TabPages.Add(page);
        }

        /// <summary>Selecting in both directions between a table with its 3D view and AxisVM; the same three buttons in every tab.</summary>
        private void AxisButtons(FlowLayoutPanel bar, Func<LiveTable<SpanInfo>> table, View3D v, Action<List<SpanInfo>> mark)
        {
            bar.Controls.Add(SmallButton("Select in AxisVM", (s, e) => { List<SpanInfo> c = table().Chosen; SelectInAxis(c.Count > 0 ? c : table().Shown); }));
            bar.Controls.Add(SmallButton("Take selection from AxisVM", (s, e) => { HashSet<int> on = TakeFromAxis(); List<SpanInfo> c = beams.Where(b => b.Lines.Any(on.Contains)).ToList(); table().Choose(c); mark(c); SetStatus(c.Count == 0 ? "None of the beams in this table is selected in AxisVM." : Kit.Count(c.Count, "beam", "beams") + " chosen, as selected in AxisVM."); }));
            bar.Controls.Add(SmallButton("Zoom to chosen", (s, e) => v.ZoomTo(new HashSet<int>(table().Chosen.Select(b => b.Index)))));
        }
        private HashSet<int> TakeFromAxis() { int skipped; return new HashSet<int>(backend.SelectedLines(out skipped, false)); }
        private void SelectInAxis(IEnumerable<SpanInfo> spans) { List<SpanInfo> all = spans.ToList(); if (all.Count == 0) return; SetStatus("Selecting in AxisVM..."); Update(); backend.Select(all.SelectMany(b => b.Lines)); SetStatus(Kit.Count(all.Count, "beam", "beams") + " selected in AxisVM."); }
        private void Pick(int index, View3D v, LiveTable<SpanInfo> table, Action<List<SpanInfo>> mark)
        {
            SpanInfo b = beams.FirstOrDefault(x => x.Index == index); if (b == null) return; List<SpanInfo> c = v.Adding ? table.Chosen : new List<SpanInfo>(); if (!c.Remove(b)) c.Add(b); table.Choose(c); mark(c);
        }
        private void Mark(List<SpanInfo> rows) { memberView.Mark(rows.Select(b => b.Index)); }

        /// <summary>A beam for the 3D view.</summary>
        private Bar3 BarOf(SpanInfo s)
        {
            Bar3 size = s.Lines.Count > 0 ? backend.Bar(s.Lines[0]) : null; Bar3 b = new Bar3(s.Index, P(s.Start), P(s.End)); if (size != null) { b.Width = size.Width; b.Depth = size.Depth; b.Up = size.Up; } b.Tip = s.Group + " " + s.Label + "\n" + s.Material + " " + s.Section + "\nl = " + F(s.Length, 2) + " m"; return b;
        }
        private bool viewed;
        private void ShowMembers()
        {
            Scene3 s = new Scene3(); foreach (SpanInfo b in beams) { Bar3 x = BarOf(b); x.Colour = b.Group == "Floor" ? Scene3.Blue : Scene3.Green; s.Bars.Add(x); }
            if (beams.Any(b => b.Group == "Floor")) s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Blue, "floor")); if (beams.Any(b => b.Group == "Roof")) s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Green, "roof"));
            memberView.Show(s, viewed && memberView.Moved); memberView.Mark(memberTable.Chosen.Select(b => b.Index));
        }

        /// <summary>The Guide tab: what the span types mean, how spans are split, and the steps.</summary>
        private void BuildGuideTab()
        {
            TabPage page = Page("6  Guide");
            Words help = new Words(
                "1. Select timber beams or ribs in AxisVM. Keep this window open.\n" +
                "2. Members: add the selection as floor or roof.\n" +
                "3. Look at the loads, the limits and the vibration settings. The defaults follow the load groups and the Dutch annex.\n" +
                "4. Vibration: joists and floor widths are found in the model. Look at them in the 3D view and change what is not right.\n" +
                "5. Run the linear static analysis in AxisVM, and the vibration analysis if f1 comes from AxisVM.\n" +
                "6. Press Run check. Results shows every beam in 3D and its calculation.", Kit.Body, Kit.Ink) { Dock = DockStyle.Bottom, Height = Kit.S(130) };
            page.Controls.Add(Part("What do the span types mean?", null, typesGuide, help));
            tabs.TabPages.Add(page);
        }

        private void AddSelection(bool floor)
        {
            Cursor = Cursors.WaitCursor; try
            {
                int skipped; List<int> ids = backend.SelectedLines(out skipped);
                if (ids.Count == 0) { Say("Nothing to add", "Select timber beams or ribs in AxisVM first." + (skipped > 0 ? " The " + Kit.Count(skipped, "selected line is", "selected lines are") + " no beam or rib." : ""), Tone.Info); return; }
                List<int> target = floor ? st.FloorLines : st.RoofLines, other = floor ? st.RoofLines : st.FloorLines; HashSet<int> now = new HashSet<int>(ids), had = new HashSet<int>(target); int moved = other.RemoveAll(now.Contains), added = 0; foreach (int id in ids) if (had.Add(id)) { target.Add(id); added++; }
                FillMembers(); SetStatus(Kit.Count(added, "line", "lines") + " added to " + (floor ? "Floor" : "Roof") + (moved > 0 ? ", " + moved + " moved from the other group" : "") + (skipped > 0 ? "; " + skipped + " that are no beam or rib left out" : "") + ".");
            }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>Finds the beams again and shows them in both tables and views.</summary>
        private void FillMembers()
        {
            HashSet<int> a = new HashSet<int>(memberTable.Chosen.SelectMany(b => b.Lines)), c = new HashSet<int>(vibTable.Chosen.SelectMany(b => b.Lines)); beamNotes.Clear();
            try { beams = st.FloorLines.Count + st.RoofLines.Count == 0 ? new List<SpanInfo>() : backend.Preview(st, beamNotes); } catch (Exception ex) { beams = new List<SpanInfo>(); beamNotes.Add("The beams could not be read: " + ex.Message); }
            memberTable.Set(beams); memberTable.Choose(beams.Where(b => b.Lines.Any(a.Contains))); left.Text = string.Join("  ", beamNotes); left.Height = left.Text.Length == 0 ? 0 : Kit.S(38);
            Chip = beams.Count(b => b.Group == "Floor") + " floor · " + beams.Count(b => b.Group == "Roof") + " roof"; ShowMembers(); viewed = true; FillVib(c);
        }

        // ------------------------------------------------------------------
        // 2 Loads
        // ------------------------------------------------------------------

        private void BuildLoadsTab()
        {
            TabPage page = Page("2  Loads");
            FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            top.Controls.Add(new Label { Text = "Combinations", AutoSize = true, Margin = new Padding(0, 8, 6, 0) });
            foreach (LoadSource ls in Enum.GetValues(typeof(LoadSource))) sourceBox.Items.Add(DescriptionEnumConverter.Text(ls));
            sourceBox.SelectedIndex = (int)st.LoadSource;
            sourceBox.SelectedIndexChanged += (s, e) => { st.LoadSource = (LoadSource)sourceBox.SelectedIndex; comboList.Enabled = st.LoadSource == LoadSource.AxisVMCombinations; UpdateLoadSummary(); };
            top.Controls.Add(sourceBox);
            top.Controls.Add(SmallButton("Reload from model", (s, e) => ReloadLoads()));
            top.Controls.Add(SmallButton("Reset to load groups", (s, e) => { st.Cases.Clear(); FillCaseGrid(); UpdateLoadSummary(); }));
            top.Controls.Add(SmallButton("Preview combinations", (s, e) => PreviewCombinations()));
            top.Controls.Add(loadSummary);

            StyleGrid(caseGrid);
            caseGrid.AllowUserToAddRows = false;
            caseGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Case", HeaderText = "Load case", ReadOnly = true, FillWeight = 160 });
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Type", ReadOnly = true, FillWeight = 70 });
            DataGridViewComboBoxColumn role = new DataGridViewComboBoxColumn { Name = "Role", HeaderText = "Role", FillWeight = 85, FlatStyle = FlatStyle.Flat };
            role.Items.AddRange("Permanent", "Variable", "Ignore");
            caseGrid.Columns.Add(role);
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Group", HeaderText = "Group", FillWeight = 110 });
            caseGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Excl", HeaderText = "Exclusive", FillWeight = 55 });
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Psi0", HeaderText = "ψ0", FillWeight = 40 });
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Psi1", HeaderText = "ψ1", FillWeight = 40 });
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Psi2", HeaderText = "ψ2", FillWeight = 40 });
            caseGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Moves", HeaderText = "Mass", FillWeight = 42, ToolTipText = "Vibration: tick the loads that lie on the floor and move with it. " + MassShare.Why });
            caseGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mass", HeaderText = "%", FillWeight = 40, ToolTipText = "How much of this load counts as mass. " + MassShare.Why });
            caseGrid.CellValueChanged += (s, e) => { if (!filling) { if (e.RowIndex >= 0 && e.ColumnIndex >= 0) FollowMass(e.RowIndex, caseGrid.Columns[e.ColumnIndex].Name); CommitCases(); UpdateLoadSummary(); } };
            caseGrid.CurrentCellDirtyStateChanged += (s, e) => { if (caseGrid.IsCurrentCellDirty) caseGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            caseGrid.DataError += (s, e) => { e.ThrowException = false; };

            FlowLayoutPanel cb = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            cb.Controls.Add(SmallButton("Tick all SLS", (s, e) => { for (int i = 0; i < comboList.Items.Count; i++) comboList.SetItemChecked(i, ((ComboItem)comboList.Items[i]).C.IsSls); }));
            cb.Controls.Add(SmallButton("Untick all", (s, e) => { for (int i = 0; i < comboList.Items.Count; i++) comboList.SetItemChecked(i, false); }));
            comboList.ItemCheck += (s, e) => BeginInvoke((Action)(() => { CommitCombos(); UpdateLoadSummary(); }));
            Panel combos = Part("AxisVM combinations", "Used when the source is the existing combinations.", comboList, cb);
            Panel caseBox = Part("Which load cases count, and how?", "Role, group and ψ come from the AxisVM load groups. Type to change them; that is saved for this model. The model itself is not changed. Mass, for vibration: tick the loads that lie on the floor. Dead load counts 100 %, a live load 10 % unless you type another value.", caseGrid);
            page.Controls.Add(Split(Orientation.Vertical, caseBox, combos, 0.66));
            page.Controls.Add(top);
            tabs.TabPages.Add(page);
        }

        private class ComboItem
        {
            public ModelCombination C;
            public override string ToString() { return C.Name + "   [" + C.TypeName + "]"; }
        }

        private void ReloadLoads()
        {
            try
            {
                modelCases = backend.ReadLoadCases();
                modelCombos = backend.ReadCombinations();
            }
            catch (Exception ex) { SetStatus("Could not read loads: " + ex.Message); }
            FillCaseGrid();
            filling = true;
            comboList.Items.Clear();
            foreach (ModelCombination c in modelCombos)
                comboList.Items.Add(new ComboItem { C = c }, st.SelectedCombinations.Contains(c.Name));
            comboList.Enabled = st.LoadSource == LoadSource.AxisVMCombinations;
            filling = false;
            UpdateLoadSummary();
        }

        private void FillCaseGrid()
        {
            filling = true;
            caseGrid.Rows.Clear();
            Dictionary<int, SlsLoadCase> eff = TimberSlsBackend.EffectiveCases(modelCases, st);
            foreach (ModelLoadCase mc in modelCases)
            {
                SlsLoadCase c = eff[mc.Id];
                caseGrid.Rows.Add(mc.Name, mc.Type, c.Role.ToString(), c.Group, c.Exclusive, F(c.Psi0, 2), F(c.Psi1, 2), F(c.Psi2, 2), c.Mass != 0, Share(c.Mass));
            }
            filling = false;
        }

        /// <summary>A case that gets a role as variable load by hand is taken for a live load.</summary>
        private static bool Live(ModelLoadCase m, LoadRole role) { return role == LoadRole.Variable && (m.Default.Imposed || m.Default.Role != LoadRole.Variable); }

        /// <summary>The mass share goes along with the role and ψ, unless somebody typed another one.</summary>
        private void FollowMass(int row, string column)
        {
            if (row >= modelCases.Count || caseGrid.Rows.Count != modelCases.Count) return; Action<double> put = x => { filling = true; caseGrid.Rows[row].Cells["Mass"].Value = Share(x); caseGrid.Rows[row].Cells["Moves"].Value = x != 0; filling = false; };
            if (column == "Moves") { LoadRole now0; Enum.TryParse(Convert.ToString(caseGrid.Rows[row].Cells["Role"].Value), out now0); put(Convert.ToBoolean(caseGrid.Rows[row].Cells["Moves"].Value ?? false) ? MassShare.Ticked(new SlsLoadCase { Role = now0 }) : 0); return; } if (column == "Mass") { put(Math.Max(0, Math.Min(100, ParseD(caseGrid.Rows[row].Cells["Mass"].Value, 0)))); return; }
            SlsLoadCase was = TimberSlsBackend.EffectiveCases(modelCases, st)[modelCases[row].Id]; if (Math.Abs(was.Mass - MassShare.Of(was)) > 1e-9) return;
            DataGridViewRow r = caseGrid.Rows[row]; LoadRole role; Enum.TryParse(Convert.ToString(r.Cells["Role"].Value), out role);
            SlsLoadCase now = new SlsLoadCase { Name = was.Name, Group = Convert.ToString(r.Cells["Group"].Value) ?? "", Role = role, Imposed = Live(modelCases[row], role), Psi0 = ParseD(r.Cells["Psi0"].Value, 0), Psi1 = ParseD(r.Cells["Psi1"].Value, 0), Psi2 = ParseD(r.Cells["Psi2"].Value, 0) };
            put(MassShare.Of(now));
        }
        private static string Share(double x) { return x == 0 ? "" : x.ToString("0.##", CultureInfo.InvariantCulture); }

        /// <summary>The grid becomes the per-case overrides (only rows that differ from the model's load groups).</summary>
        private void CommitCases()
        {
            if (caseGrid.Rows.Count != modelCases.Count) return;
            List<CaseOverride> list = new List<CaseOverride>();
            for (int i = 0; i < modelCases.Count; i++)
            {
                DataGridViewRow r = caseGrid.Rows[i];
                LoadRole role;
                Enum.TryParse(Convert.ToString(r.Cells["Role"].Value), out role);
                CaseOverride o = new CaseOverride
                {
                    Name = modelCases[i].Name, Role = role, Group = Convert.ToString(r.Cells["Group"].Value) ?? "",
                    Exclusive = Convert.ToBoolean(r.Cells["Excl"].Value ?? false),
                    Psi0 = ParseD(r.Cells["Psi0"].Value, 0), Psi1 = ParseD(r.Cells["Psi1"].Value, 0), Psi2 = ParseD(r.Cells["Psi2"].Value, 0),
                    Imposed = Live(modelCases[i], role), Mass = ParseD(r.Cells["Mass"].Value, 0)
                };
                SlsLoadCase d = modelCases[i].Default;
                bool same = d.Role == o.Role && (d.Group ?? "") == o.Group && d.Exclusive == o.Exclusive && Math.Abs(d.Psi0 - o.Psi0) < 1e-9 &&
                            Math.Abs(d.Psi1 - o.Psi1) < 1e-9 && Math.Abs(d.Psi2 - o.Psi2) < 1e-9; o.MassOnly = same;
                if (!same || Math.Abs(MassShare.Of(d) - o.Mass) >= 1e-9) list.Add(o);
            }
            st.Cases = list;
        }

        private void CommitCombos()
        {
            if (filling) return;
            st.SelectedCombinations = comboList.CheckedItems.Cast<ComboItem>().Select(c => c.C.Name).ToList();
        }

        private List<SlsCombination> CurrentCombinations(out List<string> msgs)
        {
            msgs = new List<string>();
            return backend.Combinations(st, TimberSlsBackend.EffectiveCases(modelCases, st), msgs);
        }

        private void UpdateLoadSummary()
        {
            if (filling) return;
            try
            {
                List<string> msgs;
                List<SlsCombination> c = CurrentCombinations(out msgs);
                loadSummary.Text = Kit.Count(c.Count, "combination", "combinations") + " will be checked" + (msgs.Count > 0 ? "  (" + msgs[0] + ")" : "");
            }
            catch (Exception ex) { loadSummary.Text = ex.Message; }
        }

        private void PreviewCombinations()
        {
            List<string> msgs;
            List<SlsCombination> combos = CurrentCombinations(out msgs);
            Dictionary<int, SlsLoadCase> cases = TimberSlsBackend.EffectiveCases(modelCases, st);
            StringBuilder sb = new StringBuilder();
            foreach (string m in msgs) sb.AppendLine("Note: " + m);
            sb.AppendLine(combos.Count + " combination(s). Per load case: inst = factor in w_inst, creep = share × kdef, w1 = share in w1 (G + ψ2Q).");
            sb.AppendLine();
            foreach (SlsCombination c in combos.Take(400))
            {
                sb.AppendLine(c.Name);
                foreach (SlsTerm t in c.Terms)
                    sb.AppendLine("    " + (cases.ContainsKey(t.CaseId) ? cases[t.CaseId].Name : "#" + t.CaseId).PadRight(28) +
                        " inst " + F(t.Inst, 2) + "   creep " + F(t.Creep, 2) + "   w1 " + F(t.W1, 2) + "   freq " + F(t.Freq, 2));
            }
            if (combos.Count > 400) sb.AppendLine("... " + (combos.Count - 400) + " more");
            ShowText("Combinations", sb.ToString());
        }

        private void ShowText(string title, string text)
        {
            TextForm f = new TextForm(ModelScene.Icon("TimberSls"), title, "Every combination with the factor of each load case.", text);
            f.Show(this);
        }

        // ------------------------------------------------------------------
        // 3 Deflection
        // ------------------------------------------------------------------

        private void BuildDeflectionTab()
        {
            TabPage page = Page("3  Deflection");
            FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            top.Controls.Add(new Label { Text = "Group", AutoSize = true, Margin = new Padding(0, 8, 6, 0) });
            groupBox.Items.AddRange(new object[] { "Floor", "Roof" });
            groupBox.SelectedIndex = 0;
            groupBox.SelectedIndexChanged += (s, e) => ShowGroup((string)groupBox.SelectedItem);
            top.Controls.Add(groupBox);
            top.Controls.Add(new Label { Text = "Floor and roof have their own creep, precamber and limits.", AutoSize = true, Margin = new Padding(0, 8, 12, 0), ForeColor = Kit.Ink2 }); top.Controls.Add(BoardsButton());

            FlowLayoutPanel presetBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            presetBar.Controls.Add(new Label { Text = "Preset", AutoSize = true, Margin = new Padding(0, 8, 6, 0) });
            presetBox.Items.AddRange(TimberSlsPresets.Names);
            presetBox.SelectedIndex = 0;
            presetBar.Controls.Add(presetBox);
            presetBar.Controls.Add(SmallButton("Use these limits", (s, e) =>
            {
                st.Group(shownGroup).Rows = TimberSlsPresets.Rows((string)presetBox.SelectedItem);
                FillRows();
            }));

            groupGrid.PropertyValueChanged += (s, e) => ShowGroupSettings();
            StyleGrid(rowGrid);
            rowGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            rowGrid.AllowUserToAddRows = true;
            rowGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "On", HeaderText = "On", FillWeight = 30 });
            DataGridViewComboBoxColumn q = new DataGridViewComboBoxColumn { Name = "Check", HeaderText = "Check", FillWeight = 170, FlatStyle = FlatStyle.Flat };
            foreach (SlsQuantity v in Enum.GetValues(typeof(SlsQuantity))) q.Items.Add(TimberSlsMath.QuantityName(v));
            rowGrid.Columns.Add(q);
            DataGridViewComboBoxColumn ratio = new DataGridViewComboBoxColumn { Name = "Ratio", HeaderText = "Relative  l_rep / x", FillWeight = 90, FlatStyle = FlatStyle.Flat };
            ratio.Items.AddRange("-", "150", "200", "250", "300", "333.33", "350", "400", "500");
            rowGrid.Columns.Add(ratio);
            rowGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Abs", HeaderText = "Absolute [mm] (blank = none)", FillWeight = 90 });
            rowGrid.DataError += (s, e) => { e.ThrowException = false; };
            rowGrid.EditingControlShowing += (s, e) =>
            {
                // The ratio dropdown also takes typed values (custom)
                ComboBox cb = e.Control as ComboBox;
                if (cb != null && rowGrid.CurrentCell.ColumnIndex == 2) { cb.DropDownStyle = ComboBoxStyle.DropDown; }
            };
            rowGrid.CellValidating += (s, e) =>
            {
                if (e.ColumnIndex != 2) return;
                string text = Convert.ToString(e.FormattedValue);
                DataGridViewComboBoxColumn col = (DataGridViewComboBoxColumn)rowGrid.Columns[2];
                if (!string.IsNullOrWhiteSpace(text) && !col.Items.Contains(text)) col.Items.Add(text);
                rowGrid.Rows[e.RowIndex].Cells[2].Value = text;
            };

            rowGrid.CurrentCellChanged += (s, e) =>
            {
                if (rowGrid.CurrentRow == null || rowGrid.CurrentRow.IsNewRow) { termsGuide.Highlight = null; return; }
                string qn = Convert.ToString(rowGrid.CurrentRow.Cells["Check"].Value);
                termsGuide.Highlight = Enum.GetValues(typeof(SlsQuantity)).Cast<SlsQuantity>().Where(v => TimberSlsMath.QuantityName(v) == qn).Cast<SlsQuantity?>().FirstOrDefault();
            };

            Panel limits = Part("Which limits apply?", "Every ticked row is checked. With a relative and an absolute limit, the smaller one counts. Click a row to see what it measures.",
                Split(Orientation.Horizontal, rowGrid, termsGuide, 0.3), presetBar);
            page.Controls.Add(Split(Orientation.Vertical, Part("Creep, kdef and precamber", null, groupGrid), limits, 0.36));
            page.Controls.Add(top);
            tabs.TabPages.Add(page);
        }

        private void ShowGroupSettings() { GroupSettings g = st.Group(shownGroup); groupGrid.SelectedObject = new ShownSettings(g, g.Shows); }
        private void ShowGroup(string name)
        {
            if (rowsShown) CommitRows();
            rowsShown = true;
            shownGroup = name;
            ShowGroupSettings();
            FillRows();
        }

        private void FillRows()
        {
            rowGrid.Rows.Clear();
            DataGridViewComboBoxColumn ratioCol = (DataGridViewComboBoxColumn)rowGrid.Columns["Ratio"];
            foreach (LimitRow r in st.Group(shownGroup).Rows)
            {
                string ratio = r.Ratio > 0 ? r.Ratio.ToString("0.##", CultureInfo.InvariantCulture) : "-";
                if (!ratioCol.Items.Contains(ratio)) ratioCol.Items.Add(ratio);
                rowGrid.Rows.Add(r.Enabled, TimberSlsMath.QuantityName(r.Quantity), ratio, r.AbsMm > 0 ? r.AbsMm.ToString("0.##", CultureInfo.InvariantCulture) : "");
            }
        }

        private void CommitRows()
        {
            if (rowGrid.Columns.Count == 0 || !rowsShown) return;
            rowGrid.EndEdit();
            List<LimitRow> rows = new List<LimitRow>();
            foreach (DataGridViewRow r in rowGrid.Rows)
            {
                if (r.IsNewRow) continue;
                string qn = Convert.ToString(r.Cells["Check"].Value);
                SlsQuantity q = Enum.GetValues(typeof(SlsQuantity)).Cast<SlsQuantity>().FirstOrDefault(v => TimberSlsMath.QuantityName(v) == qn);
                if (string.IsNullOrEmpty(qn)) continue;
                rows.Add(new LimitRow(q, ParseD(r.Cells["Ratio"].Value, 0), ParseD(r.Cells["Abs"].Value, 0))
                {
                    Enabled = r.Cells["On"].Value == null || Convert.ToBoolean(r.Cells["On"].Value)
                });
            }
            st.Group(shownGroup).Rows = rows;
        }

        // ------------------------------------------------------------------
        // 4 Vibration
        // ------------------------------------------------------------------

        private static readonly string[] RoleNames = Enum.GetValues(typeof(FloorRole)).Cast<FloorRole>().Select(r => DescriptionEnumConverter.Text(r)).ToArray();
        private readonly View3D floorView = new View3D(300) { Dock = DockStyle.Fill }; private readonly Label limitsLabel = new Label { Dock = DockStyle.Top, AutoSize = false, Height = Kit.S(56), BackColor = Color.FromArgb(0xFD, 0xF3, 0xE1), ForeColor = Kit.Ink2, Font = Kit.Text(12f, false), Padding = new Padding(Kit.S(10), Kit.S(5), Kit.S(8), Kit.S(4)), UseMnemonic = false };
        private readonly Picker roleBox = new Picker { Width = Kit.S(140) }; private readonly ComboBox spacingBox = new ComboBox { Width = Kit.S(70), Font = Kit.Body }; private readonly TextBox widthBox = new TextBox { Width = Kit.S(60), Font = Kit.Body }; private Label spacingLabel;

        private VibOverride OwnOf(SpanInfo b) { return st.VibFor(b.Lines) ?? new VibOverride(); }
        /// <summary>Changes the own values of a beam; they are kept for every line of it.</summary>
        private void Own(SpanInfo b, Action<VibOverride> change)
        {
            VibOverride was = OwnOf(b); foreach (int l in b.Lines) { VibOverride o = new VibOverride { Line = l, Role = was.Role, Width = was.Width, Spacing = was.Spacing, EiT = was.EiT, EiDeckL = was.EiDeckL, PermanentLoad = was.PermanentLoad, ImposedLoad = was.ImposedLoad, Mass = was.Mass }; change(o); if (o.IsEmpty) st.VibOverrides.Remove(l); else st.VibOverrides[l] = o; }
        }
        private LiveColumn<SpanInfo> Number(string name, string head, string hint, Func<VibOverride, double> own, Action<VibOverride, double> put, Func<SpanInfo, double> found)
        {
            return new LiveColumn<SpanInfo> { Name = name, Header = head, Hint = hint, Weight = 52, Own = b => !double.IsNaN(own(OwnOf(b))), Put = (b, v) => { double x = v.Length == 0 ? double.NaN : ParseD(v, double.NaN); if (x < 0) x = double.NaN; Own(b, o => put(o, x)); }, Text = b => { double x = own(OwnOf(b)); if (double.IsNaN(x)) x = found(b); return double.IsNaN(x) ? "" : x.ToString("0.###", CultureInfo.InvariantCulture); } };
        }
        private static bool IsJoist(SpanInfo b) { return b.Field.Role == FloorRole.Joist; }

        private void BuildVibrationTab()
        {
            TabPage page = Page("4  Vibration"); VibrationSettings v = st.Vibration;
            vibTable = new LiveTable<SpanInfo>(
                new LiveColumn<SpanInfo> { Name = "Beam", Header = "Beam", Weight = 78, Text = b => b.Label }, new LiveColumn<SpanInfo> { Name = "L", Header = "l [m]", Weight = 36, Text = b => F(b.Length, 2) },
                new LiveColumn<SpanInfo> { Name = "Role", Header = "Floor type", Weight = 74, Choices = RoleNames, Own = b => OwnOf(b).Role != FloorRole.Auto, Text = b => DescriptionEnumConverter.Text(OwnOf(b).Role), Put = (b, t) => { int i = Array.IndexOf(RoleNames, t); if (i >= 0) Own(b, o => { o.Role = (FloorRole)i; if (o.Role != FloorRole.Joist && o.Role != FloorRole.Auto) o.Spacing = double.NaN; }); } },
                new LiveColumn<SpanInfo> { Name = "As", Header = "Checked as", Weight = 124, Text = b => (IsJoist(b) ? "joist" : b.Field.Role == FloorRole.Beam ? "beam" : "not checked") + ": " + b.Field.Why },
                Number("b", "Floor width b [m]", "From the middle of the beam to the closest parallel beam; on both sides: the average. Grey: found in the model. Type to change it, Delete to go back.", o => o.Width, (o, x) => o.Width = x, b => b.Field.Role == FloorRole.None ? double.NaN : b.Field.Width),
                Number("s", "Joist spacing s [m]", "Only for joists.", o => o.Spacing, (o, x) => o.Spacing = x, b => IsJoist(b) ? b.Field.Spacing : double.NaN),
                Number("eiT", "(EI)_T across [Nm²/m]", "Stiffness of the floor across the joists: the board of the model, or the usual value.", o => o.EiT, (o, x) => o.EiT = x, b => IsJoist(b) ? b.Field.Across : double.NaN),
                Number("eiDeckL", "Extra (EI)_L [Nm²/m]", "Stiffness of the deck along the joists.", o => o.EiDeckL, (o, x) => o.EiDeckL = x, b => st.Vibration.InUse().EiDeckLongitudinal),
                Number("g", "Permanent g [kN/m²]", "", o => o.PermanentLoad, (o, x) => o.PermanentLoad = x, b => st.Vibration.PermanentLoad), Number("q", "Imposed q [kN/m²]", "", o => o.ImposedLoad, (o, x) => o.ImposedLoad = x, b => st.Vibration.ImposedLoad),
                Number("m", "Mass m [kg/m²]", "Grey: from the loads of the model, after a check.", o => o.Mass, (o, x) => o.Mass = x, b => { SpanResult r = LastOf(b); return r == null ? double.NaN : r.Vib25In != null ? Math.Round(r.Vib25In.Mass, 1) : r.Vib04In != null ? Math.Round(r.Vib04In.Mass, 1) : double.NaN; }),
                new LiveColumn<SpanInfo> { Name = "Last", Header = "Last check", Weight = 64, Text = b => { SpanResult r = LastOf(b); return r == null || double.IsNaN(r.VibUc) ? "" : F(r.Vib25 != null ? r.Vib25.F1 : r.Vib04.F1, 1) + " Hz, " + F(r.VibUc, 2); }, Back = b => { SpanResult r = LastOf(b); return r == null || double.IsNaN(r.VibUc) ? (Color?)null : Tint(SlsColours.Of(r.VibUc)); } });
            vibTable.Edited += Refind; vibTable.Chose += () => ShowFloor(true); floorView.Picked += id => Pick(id, floorView, vibTable, rows => ShowFloor(true));

            vibGrid.PropertyValueChanged += (s, e) => { ShowVibSettings(); Refind(); };
            FlowLayoutPanel set = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true }; Func<string, Label> lab = t => new Label { Text = t, AutoSize = true, Margin = new Padding(Kit.S(6), Kit.S(9), Kit.S(4), 0) };
            roleBox.Items.AddRange(RoleNames); roleBox.SelectedIndex = 0; roleBox.Margin = spacingBox.Margin = widthBox.Margin = new Padding(0, Kit.S(5), Kit.S(4), 0); spacingBox.Items.AddRange(new object[] { "", "0.3", "0.4", "0.45", "0.6" }); spacingLabel = lab("spacing [m]"); Label chosen = lab("Chosen beams are");
            roleBox.SelectedIndexChanged += (s, e) => spacingBox.Visible = spacingLabel.Visible = roleBox.SelectedIndex == (int)FloorRole.Joist; spacingBox.Visible = spacingLabel.Visible = false;
            set.Controls.AddRange(new Control[] { chosen, roleBox, spacingLabel, spacingBox, lab("floor width [m]"), widthBox, SmallButton("Set", (s, e) => SetChosen()), SmallButton("Back to automatic", (s, e) => { foreach (SpanInfo b in vibTable.Chosen) foreach (int l in b.Lines) st.VibOverrides.Remove(l); Refind(); }) });
            FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true }; AxisButtons(bar, () => vibTable, floorView, rows => ShowFloor(true)); bar.Controls.Add(BoardsButton());
            Panel members = Part("Joist or beam, and how much floor?", "Found in the model and shown in grey. Choose beams here or in the 3D view to change them.", vibTable, bar);
            Panel picture = new Panel { Dock = DockStyle.Fill, BackColor = Kit.Paper }; picture.Controls.Add(floorView); picture.Controls.Add(set);
            KitTabs lower = new KitTabs(); TabPage a = new TabPage("Settings"), c = new TabPage("The formulas"); a.Controls.Add(vibGrid); c.Controls.Add(vibHelp); lower.TabPages.Add(a); lower.TabPages.Add(c);
            page.Controls.Add(Split(Orientation.Vertical, Split(Orientation.Horizontal, members, lower, 0.56), picture, 0.55)); page.Controls.Add(limitsLabel); tabs.TabPages.Add(page); ShowVibSettings();
        }

        /// <summary>Only the settings and columns that count with the present choices.</summary>
        private void ShowVibSettings()
        {
            VibrationSettings v = st.Vibration; vibGrid.SelectedObject = new ShownSettings(v, v.Shows); limitsLabel.Text = v.Method == VibrationMethod.Off ? "The vibration is not checked." : v.Limits(); bool typed = v.MassFrom == MassSource.Typed;
            vibTable.ShowColumn("g", typed || st.VibOverrides.Values.Any(o => !double.IsNaN(o.PermanentLoad))); vibTable.ShowColumn("q", typed && v.Method == VibrationMethod.En1995_2025 || st.VibOverrides.Values.Any(o => !double.IsNaN(o.ImposedLoad)));
            vibTable.ShowColumn("eiDeckL", v.FieldFrom == FieldSource.Typed || st.VibOverrides.Values.Any(o => !double.IsNaN(o.EiDeckL))); bool joists = beams.Any(b => b.Group == "Floor" && IsJoist(b)); vibTable.ShowColumn("s", joists); vibTable.ShowColumn("eiT", joists); UpdateVibHelp();
        }
        private void SetChosen()
        {
            List<SpanInfo> rows = vibTable.Chosen; if (rows.Count == 0) { SetStatus("Choose beams in the table or in the 3D view first. Ctrl + click takes more than one."); return; } FloorRole role = (FloorRole)roleBox.SelectedIndex; double s = ParseD(spacingBox.Text, double.NaN), w = ParseD(widthBox.Text, double.NaN);
            if (spacingBox.Visible && spacingBox.Text.Trim().Length > 0 && !(s > 0) || widthBox.Text.Trim().Length > 0 && !(w > 0)) { SetStatus("Type the spacing and the width in m, for example 0.6."); return; }
            foreach (SpanInfo b in rows) Own(b, o => { o.Role = role; o.Spacing = role == FloorRole.Joist && s > 0 ? s : double.NaN; if (w > 0) o.Width = w; }); Refind(); SetStatus(Kit.Count(rows.Count, "beam", "beams") + ": " + RoleNames[(int)role].ToLowerInvariant() + ".");
        }
        /// <summary>Role, width and spacing again after a change; the beams themselves stay.</summary>
        private void Refind() { try { backend.FindFields(beams, st); } catch (Exception ex) { SetStatus("The floor widths could not be found: " + ex.Message); } ShowVibSettings(); vibTable.Invalidate(); ShowFloor(true); }
        private void FillVib(HashSet<int> keep) { List<SpanInfo> floor = beams.Where(b => b.Group == "Floor").ToList(); vibTable.Set(floor); vibTable.Choose(floor.Where(b => b.Lines.Any(keep.Contains))); ShowVibSettings(); ShowFloor(floorShown); floorShown = floor.Count > 0; }
        private bool floorShown;

        /// <summary>Joists, beams and what is no floor, each in its colour; the chosen ones with the strip of floor they carry.</summary>
        private void ShowFloor(bool keepView)
        {
            Scene3 s = new Scene3(); List<SpanInfo> chosen = vibTable.Chosen; HashSet<SpanInfo> strips = new HashSet<SpanInfo>(chosen.Take(40)); FloorRole[] order = { FloorRole.Joist, FloorRole.Beam, FloorRole.None }; System.Windows.Media.Color[] colour = { Scene3.Blue, Scene3.Green, Scene3.Quiet }; string[] name = { "joist", "beam without joists", "not checked" }; int[] n = new int[3];
            foreach (SpanInfo b in beams)
            {
                if (b.Group != "Floor") continue; int k = Math.Max(0, Array.IndexOf(order, b.Field.Role)); n[k]++; Bar3 x = BarOf(b); x.Colour = colour[k]; FloorField f = b.Field; x.Tip += "\n" + name[k] + (f.Role == FloorRole.None ? ": " + f.Why : ", floor width " + (double.IsNaN(f.Width) ? "?" : F(f.Width, 2) + " m") + (IsJoist(b) ? ", spacing " + F(f.Spacing, 2) + " m" : "")); s.Bars.Add(x);
                if (!strips.Contains(b) || f.Role == FloorRole.None || !(f.Each > 0)) continue;
                Vec t = (b.End - b.Start).Unit, side = new Vec(-t.Y, t.X, 0).Unit, up = new Vec(0, 0, x.Depth / 2 + 0.01); bool found = Math.Abs(f.Each - f.Strip) < 1e-6; double l = !found ? f.Each / 2 : double.IsNaN(f.Right) ? f.Left : double.IsNaN(f.Left) ? 0 : f.Left / 2, r = !found ? f.Each / 2 : double.IsNaN(f.Left) ? f.Right : double.IsNaN(f.Right) ? 0 : f.Right / 2;
                Plate3 p = new Plate3 { Id = -5000 - b.Index, Colour = Scene3.Orange, Alpha = 90 }; foreach (Vec q in new[] { b.Start + l * side, b.End + l * side, b.End + (-r) * side, b.Start + (-r) * side }) p.Outline.Add(P(q + up)); s.Plates.Add(p);
                if (strips.Count <= 8) s.Marks.Add(new Mark3 { At = P(b.PointAt(b.Length / 2) + up), Sign = Sign3.Dot, Colour = Scene3.Orange, Label = (IsJoist(b) ? "s = " : "b = ") + F(f.Each, 2) + " m" });
            }
            for (int k = 0; k < 3; k++) if (n[k] > 0) s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(colour[k], n[k] + " " + name[k])); if (s.Plates.Count > 0) s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Orange, "chosen, with its floor"));
            floorView.Show(s, keepView); floorView.Mark(chosen.Select(b => b.Index));
        }

        private void UpdateVibHelp()
        {
            VibrationSettings v = st.Vibration;
            string common = "\r\nFloor field: (EI)_L = E_mean·I_joist/s + deck; mass: " + (v.MassFrom == MassSource.LoadCases ? "what each beam carries in the linear results, times the share of the load case (2 Loads), ÷ (l·s)" : "the typed permanent load" +
                            (v.Method == VibrationMethod.En1995_2025 ? " + 10 % of the imposed load (9.3.1.2)" : " (unloaded floor, 7.3.3(3))")) +
                            ", ·1000/9.81, unless a mass is typed.\r\nSpans: a two-span member is a double span floor; more spans are taken as one span on the largest span.";
            switch (v.Method)
            {
                case VibrationMethod.Ec5_2004:
                    vibHelp.Text = "EN 1995-1-1:2004 §7.3.3 (residential floors)\r\n\r\n" +
                        "f1 = λ²/(2π l²)·√((EI)_L/m)     (7.5, generalised; λ = π pinned)\r\n" +
                        "f1 ≤ 8 Hz → special investigation (7.3.3(1)); a and v are still shown.\r\n" +
                        "a = c·F·l³/EI_joist·k_dist·k_amp ≤ a_lim [mm/kN]     (7.3)\r\n" +
                        "k_dist = max{0.38 − 0.08·ln[14(EI)_b/s⁴]; 0.30}  ((EI)_b N·mm²/m, s mm)\r\n" +
                        "n40 = {[(40/f1)² − 1]·(b/l)⁴·(EI)_L/(EI)_b}^0.25     (7.7)\r\n" +
                        "v = 4(0.4 + 0.6 n40)/(m b l + 200) ≤ b^(f1ζ − 1)     (7.6), (7.4)\r\n" +
                        "Defaults: ζ = 0.01; a_lim and b per UK NA (VERIFY against the NA you use)." + common;
                    break;
                case VibrationMethod.En1995_2025:
                    vibHelp.Text = "EN 1995-1-1:2025 §9.3.2 (use categories A, B, C1, C3, D)\r\n\r\n" +
                        "f1 = k_e1·k_e2·π/(2l²)·√((EI)_L/m)  (9.13), or 18/√w_sys (9.15); flexible supports (9.16)\r\n" +
                        "f1,lim = 4·f_w (9.12), ≥ 8 Hz for multi-family / levels I-II. f1 < f1,lim → resonant\r\n" +
                        "Frequency: f1 ≥ 4.5 Hz (I-IV), f1 ≥ f1,lim (V-VIII)\r\n" +
                        "Stiffness: w_1kN = F l³/(48 (EI)_L b_ef) ≤ w_lim  (9.17); b_ef (9.18) / (9.19); (9.20)\r\n" +
                        "Velocity: I_mod = 42 f_w^1.43/f1^1.3; v1 = k_red·I_mod/(M*+70); k_imp; v_rms = v_tot·(0.65−0.01f1)(1.22−11ζ)η ≤ v_rms,lim\r\n" +
                        "Acceleration (resonant): a_rms = k_res μ_res F_dyn/(√2·2ζ M*) ≤ a_rms,lim\r\n" +
                        "Table 9.1 limits are editable (category 7). The result shows the best level achieved and the UC against the target level.\r\n" +
                        "Note: 9.3.2.2(6), acceleration and velocity apply to the floor of a room, not to single girders." + common;
                    break;
                default:
                    vibHelp.Text = "Vibration is off. Choose a method under '1 Method'.";
                    break;
            }
        }

        // ------------------------------------------------------------------
        // 5 Results
        // ------------------------------------------------------------------

        /// <summary>One line of the result table, worked out once for the chosen combination.</summary>
        private sealed class Line { public SpanResult R; public RowResult Gov; public double Uc = double.NaN, Shown = double.NaN, F1 = double.NaN, Thick; public string Status = ""; /* the worse beam in the same place, drawn instead */ public Line Behind; }
        /// <summary>Chooses the beam of a line in the results, as a click does.</summary>
        internal bool Pick(int line) { Line l = lines.FirstOrDefault(x => x.R.Span.Lines.Contains(line)); if (l == null) return false; resultTable.Choose(new[] { l }); return resultTable.Chosen.Contains(l); }
        private List<Line> lines = new List<Line>(); private LiveTable<Line> resultTable; private readonly SlsVibrationView vibPicture = new SlsVibrationView { Dock = DockStyle.Fill }; private readonly CalcView calc = new CalcView { Dock = DockStyle.Fill }; private readonly KitTabs spanTabs = new KitTabs();
        private readonly Picker vibBy = new Picker { Width = Kit.S(140), Visible = false }; private readonly CheckBox inAxis = new CheckBox { Text = "Show in AxisVM", AutoSize = true, Checked = true, Font = Kit.Strong, Margin = new Padding(Kit.S(4), Kit.S(9), Kit.S(10), 0) }, onlyOver = new CheckBox { Text = "Only over 1.0", AutoSize = true, Margin = new Padding(Kit.S(4), Kit.S(9), Kit.S(10), 0) };
        /// <summary>More beams than this are coloured in AxisVM only when asked: AxisVM takes milliseconds for every piece.</summary>
        private const int ManySpans = 300;
        private bool drawn;      // the layer holds what the window shows now

        private void BuildResultsTab()
        {
            TabPage page = Page("5  Results"); FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true }; top.Controls.Add(comboBox); comboBox.Margin = vibBy.Margin = new Padding(0, Kit.S(4), Kit.S(8), 0);
            foreach (Segment r in new[] { radUc, radDefl, radVib }) { r.Size = new Size(Kit.S(104), Kit.S(32)); r.Margin = new Padding(0, Kit.S(4), Kit.S(6), 0); r.CheckedChanged += (s, e) => { if (!((Segment)s).Checked) return; vibBy.Visible = radVib.Checked; spanTabs.SelectedIndex = radVib.Checked ? 1 : spanTabs.SelectedIndex == 1 ? 0 : spanTabs.SelectedIndex; RefreshResults(); }; top.Controls.Add(r); }
            vibBy.Items.AddRange(new object[] { "By utilisation", "By frequency f1", "By level reached" }); vibBy.SelectedIndex = 0; vibBy.SelectedIndexChanged += (s, e) => { if (run != null) ShowSpans(); }; top.Controls.Add(vibBy);
            inAxis.CheckedChanged += (s, e) => { if (!filling) Colour(inAxis.Checked); }; top.Controls.Add(inAxis); onlyOver.CheckedChanged += (s, e) => resultTable.Only(onlyOver.Checked ? l => !(l.Uc <= 1) : (Func<Line, bool>)null); top.Controls.Add(onlyOver);
            top.Controls.Add(SmallButton("Select in AxisVM", (s, e) => SelectCurrent()));
            top.Controls.Add(SmallButton("Take selection from AxisVM", (s, e) => { if (run == null) return; HashSet<int> on = TakeFromAxis(); List<Line> c = lines.Where(l => l.R.Span.Lines.Any(on.Contains)).ToList(); resultTable.Choose(c); ShowSelected(); SetStatus(c.Count == 0 ? "None of the checked beams is selected in AxisVM." : Kit.Count(c.Count, "beam", "beams") + " chosen, as selected in AxisVM."); }));
            top.Controls.Add(SmallButton("Zoom to chosen", (s, e) => view.ZoomTo(new HashSet<int>(resultTable.Chosen.Select(l => l.R.Span.Index))))); top.Controls.Add(SmallButton("Report...", (s, e) => ExportReport())); top.Controls.Add(SmallButton("Export CSV", (s, e) => ExportCsv())); top.Controls.Add(SmallButton("Copy table", (s, e) => CopyTable()));
            FlowLayoutPanel look = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Visible = false }; top.Controls.Add(SmallButton("Display", (s, e) => look.Visible = !look.Visible));
            Picker scaleBox = new Picker { Width = Kit.S(150) }; foreach (ColourScale cs in Enum.GetValues(typeof(ColourScale))) scaleBox.Items.Add(DescriptionEnumConverter.Text(cs)); scaleBox.SelectedIndex = (int)st.Display.Scale;
            NumericUpDown lineBox = new NumericUpDown { Minimum = 1, Maximum = 20, DecimalPlaces = 0, Width = 52, Value = (decimal)Math.Max(1, Math.Min(20, st.Display.LineWidth)) }, textBox = new NumericUpDown { Minimum = 5, Maximum = 30, DecimalPlaces = 0, Width = 52, Value = (decimal)Math.Max(5, Math.Min(30, st.Display.LabelSize)) };
            CheckBox labelsBox = new CheckBox { Text = "Values on the members", Checked = st.Display.Labels, AutoSize = true, Margin = new Padding(10, 8, 0, 0) }; EventHandler apply = (s, e) => { st.Display.Scale = (ColourScale)scaleBox.SelectedIndex; st.Display.LineWidth = (double)lineBox.Value; st.Display.LabelSize = (double)textBox.Value; st.Display.Labels = labelsBox.Checked; TimberSlsBackend.Scale = st.Display.Scale; RefreshResults(); };
            scaleBox.SelectedIndexChanged += apply; lineBox.ValueChanged += apply; textBox.ValueChanged += apply; labelsBox.CheckedChanged += apply; Func<string, Label> lab = t => new Label { Text = t, AutoSize = true, Margin = new Padding(Kit.S(10), Kit.S(8), Kit.S(4), 0) };
            look.Controls.AddRange(new Control[] { lab("Colours"), scaleBox, labelsBox, lab("In AxisVM: line width"), lineBox, lab("text size"), textBox }); TimberSlsBackend.Scale = st.Display.Scale; comboBox.SelectedIndexChanged += (s, e) => RefreshResults();

            Func<double, string> use = x => double.IsNaN(x) ? "" : double.IsInfinity(x) || x > 99 ? "> 99" : F(x, 2); Func<double, Color?> tint = x => double.IsNaN(x) ? (Color?)null : Tint(SlsColours.Of(x));
            resultTable = new LiveTable<Line>(
                new LiveColumn<Line> { Name = "Group", Header = "Group", Weight = 38, Text = l => l.R.Span.Group }, new LiveColumn<Line> { Name = "Beam", Header = "Beam", Weight = 84, Text = l => l.R.Span.Label }, new LiveColumn<Line> { Name = "l", Header = "l [m]", Weight = 38, Text = l => F(l.R.Span.Length, 2) },
                new LiveColumn<Line> { Name = "Checked as", Header = "Checked as", Weight = 72, Text = l => l.R.Error != null ? "" : (l.R.Span.Cantilever ? l.R.Span.RootAtEnd ? "cantilever ←" : "cantilever →" : "span") + (l.R.Type == SpanType.Auto ? " (auto)" : "") }, new LiveColumn<Line> { Name = "Section", Header = "Section", Weight = 100, Text = l => l.R.Span.Material + " " + l.R.Span.Section },
                new LiveColumn<Line> { Name = "Governing check", Header = "Governing check", Weight = 120, Text = l => l.Gov == null ? l.R.Error ?? "-" : l.Gov.Row.Describe() }, new LiveColumn<Line> { Name = "Combination", Header = "Combination", Weight = 100, Text = l => l.Gov == null ? "" : l.Gov.Combination },
                new LiveColumn<Line> { Name = "w [mm]", Header = "w [mm]", Weight = 42, Text = l => l.Gov == null ? "" : F(l.Gov.W, 1) }, new LiveColumn<Line> { Name = "Limit [mm]", Header = "Limit [mm]", Weight = 42, Text = l => l.Gov == null ? "" : F(l.Gov.Limit, 1) }, new LiveColumn<Line> { Name = "UC defl.", Header = "Use deflection", Weight = 52, Text = l => l.Gov == null ? "" : use(l.Gov.Uc), Back = l => l.Gov == null ? null : tint(l.Gov.Uc) },
                new LiveColumn<Line> { Name = "f1 [Hz]", Header = "f1 [Hz]", Weight = 40, Text = l => double.IsNaN(l.F1) ? "" : F(l.F1, 1) }, new LiveColumn<Line> { Name = "UC vib.", Header = "Use vibration", Weight = 48, Text = l => use(l.R.VibUc), Back = l => tint(l.R.VibUc) }, new LiveColumn<Line> { Name = "Vibration", Header = "Vibration", Weight = 84, Text = l => l.R.VibNote ?? "" },
                new LiveColumn<Line> { Name = "UC", Header = "Use", Weight = 38, Text = l => use(l.Uc), Back = l => tint(l.Uc) }, new LiveColumn<Line> { Name = "Status", Header = "Status", Weight = 48, Text = l => l.Status, Back = l => l.Status == "Fails" || l.Status == "Error" ? Color.FromArgb(0xF9, 0xDD, 0xDA) : (Color?)null });
            resultTable.Chose += ShowSelected; view.Picked += index => { Line l = lines.FirstOrDefault(x => x.R.Span.Index == index); if (l == null) return; List<Line> c = view.Adding ? resultTable.Chosen : new List<Line>(); if (!c.Remove(l)) c.Add(l); resultTable.Choose(c); ShowSelected(); };
            Panel table = new Panel { Dock = DockStyle.Fill, BackColor = Kit.Paper }; table.Controls.Add(resultTable); table.Controls.Add(notes);
            foreach (KeyValuePair<string, Control> t in new Dictionary<string, Control> { { "Deflection", diagram }, { "Vibration", vibPicture }, { "Calculation", calc }, { "All values", details } }) { TabPage one = new TabPage(t.Key); one.Controls.Add(t.Value); spanTabs.TabPages.Add(one); } spanTabs.SelectedIndexChanged += (s, e) => ShowSelected();
            page.Controls.Add(Split(Orientation.Horizontal, Split(Orientation.Vertical, view, spanTabs, 0.54), table, 0.62)); page.Controls.Add(look); page.Controls.Add(top); tabs.TabPages.Add(page); ShowSelected();
        }

        // ------------------------------------------------------------------
        // Run
        // ------------------------------------------------------------------

        private void Commit() { memberTable.EndEdit(); vibTable.EndEdit(); CommitRows(); CommitCases(); CommitCombos(); }

        private void RunCheck()
        {
            Commit(); backend.SaveSettings(st); if (st.FloorLines.Count + st.RoofLines.Count == 0) { SetStatus("Add floor or roof members first."); tabs.SelectedIndex = 0; return; }
            Cursor = Cursors.WaitCursor; Ok.Enabled = false; SlsRun now;
            try { now = backend.Run(st, modelCases); } catch (Exception ex) { Say("The check failed", ex.Message, Tone.Bad); return; } finally { Cursor = Cursors.Default; Ok.Enabled = true; }
            if (now.Spans.Count == 0) { string why = string.Join("\n", now.Notes); SetStatus(now.Notes.Count > 0 ? now.Notes[now.Notes.Count - 1] : "Nothing was checked."); Say("Nothing was checked", why, Tone.Warn); return; }
            run = now; byLine = new Dictionary<int, SpanResult>(); foreach (SpanResult r in run.Spans) foreach (int l in r.Span.Lines) byLine[l] = r;
            filling = true; comboBox.Items.Clear(); comboBox.Items.Add("Governing of " + Kit.Count(run.Combinations.Count, "combination", "combinations")); foreach (SlsCombination c in run.Combinations) comboBox.Items.Add(c.Name); comboBox.SelectedIndex = 0;
            bool many = run.Spans.Count > ManySpans && inAxis.Checked; if (many) inAxis.Checked = false; filling = false; notes.Text = string.Join("\r\n", run.Notes); notes.Visible = run.Notes.Count > 0; sceneShown = false; tabs.SelectedIndex = 4; if (many) { backend.HideOverlay(); drawn = false; } RefreshResults(); FillMembers();
            int fails = run.Spans.Count(r => r.Status != "OK"); double max = run.Spans.Where(r => !double.IsNaN(r.Uc)).Select(r => r.Uc).DefaultIfEmpty(0).Max();
            SetStatus(Kit.Count(run.Spans.Count, "beam", "beams") + " checked. " + (fails == 0 ? "All pass" : fails + " to look at") + ", largest utilisation " + (max > 99 ? "over 99" : F(max, 2)) + "." + (many ? " Tick Show in AxisVM to colour them there; that takes some seconds with so many." : ""));
        }

        /// <summary>The selected combination after the group's creep model; null = governing over all.</summary>
        private SlsCombination ComboFor(SpanResult r, string name)
        {
            SlsCombination c = run.Combinations.FirstOrDefault(x => x.Name == name);
            if (c == null) return null;
            return TimberSlsMath.ApplyCreepModel(c, r.Settings.CreepModel, r.Settings.CreepShareG, r.Settings.CreepShareQ, run.Cases);
        }

        /// <summary>Rows and governing row of a span for the combination selector.</summary>
        private List<RowResult> RowsFor(SpanResult r, out RowResult gov)
        {
            gov = r.Governing;
            if (comboBox.SelectedIndex <= 0 || r.Error != null) return r.Rows;
            SlsCombination c = ComboFor(r, (string)comboBox.SelectedItem);
            List<RowResult> rows = new List<RowResult>();
            gov = null;
            if (c == null) return rows;
            foreach (LimitRow row in r.Settings.Rows.Where(x => x.Enabled))
            {
                RowResult rr = TimberSlsMath.CheckRow(r.Defl, new[] { c }, row, r.Kdef, r.Settings.PrecamberMm, r.LRep);
                rows.Add(rr);
                if (gov == null || rr.Uc > gov.Uc) gov = rr;
            }
            return rows;
        }

        private double ShownUc(SpanResult r, RowResult gov)
        {
            double d = gov == null ? 0 : gov.Uc, v = double.IsNaN(r.VibUc) ? 0 : r.VibUc;
            if (r.Error != null) return double.NaN;
            switch (Shows)
            {
                case 1: return d;
                case 2: return double.IsNaN(r.VibUc) ? double.NaN : v;
                default: return Math.Max(d, v);
            }
        }

        private Dictionary<SpanInfo, double> Uses() { return lines.ToDictionary(l => l.R.Span, l => l.Shown); }

        /// <summary>Coloured pieces for AxisVM: the governing row's local utilisation along each span.</summary>
        private List<TimberSlsBackend.Piece> Pieces()
        {
            List<TimberSlsBackend.Piece> pieces = new List<TimberSlsBackend.Piece>();
            SamePlace(); foreach (Line l in lines.Where(l => l.Behind == null).OrderBy(l => l.Shown))
            {
                SpanInfo s = l.R.Span; double[] use = Along(l), x = l.R.Defl == null ? null : l.R.Defl.X; if (use == null) { pieces.Add(new TimberSlsBackend.Piece { Span = s, X0 = 0, X1 = s.Length, Uc = l.Shown }); continue; }
                for (int i = 0; i + 1 < x.Length; i++) pieces.Add(new TimberSlsBackend.Piece { Span = s, X0 = s.GeoX(x[i]), X1 = s.GeoX(x[i + 1]), Uc = Math.Max(use[i], use[i + 1]) });
            }
            return pieces;
        }
        /// <summary>Deflection for its limit at every place, in the view of the deflection only; null: one value for the whole beam, its worst.</summary>
        private double[] Along(Line l)
        {
            if (Shows != 1 || l.Gov == null || l.R.Error != null || double.IsInfinity(l.Gov.Limit) || !(l.Gov.Limit > 0)) return null; SlsCombination c = ComboFor(l.R, l.Gov.Combination); if (c == null) return null;
            return TimberSlsMath.Evaluate(l.R.Defl, c, l.Gov.Row.Quantity, l.R.Kdef, l.R.Settings.PrecamberMm).Select(w => Math.Abs(w) / l.Gov.Limit).ToArray();
        }

        private void RefreshResults()
        {
            if (filling || run == null) return; HashSet<int> keep = new HashSet<int>(resultTable.Chosen.Select(l => l.R.Span.Index)); lines = new List<Line>(run.Spans.Count);
            foreach (SpanResult r in run.Spans) { RowResult gov; RowsFor(r, out gov); lines.Add(new Line { R = r, Gov = gov, Uc = r.Error != null ? double.NaN : Math.Max(gov == null ? 0 : gov.Uc, double.IsNaN(r.VibUc) ? 0 : r.VibUc), Shown = ShownUc(r, gov), F1 = r.Vib04 != null ? r.Vib04.F1 : r.Vib25 != null ? r.Vib25.F1 : double.NaN, Status = StatusOf(r, gov) }); }
            resultTable.Set(lines); ShowSpans(); List<Line> c = lines.Where(l => keep.Contains(l.R.Span.Index)).ToList(); if (c.Count == 0 && lines.Count > 0) c.Add(lines.OrderByDescending(l => double.IsNaN(l.Shown) ? -1 : l.Shown).First()); resultTable.Choose(c); ShowSelected();
            drawn = false; if (!inAxis.Checked) return; if (lines.Count <= ManySpans) { ShowOverlay(); return; } filling = true; inAxis.Checked = false; filling = false; backend.HideOverlay(); SetStatus("Tick Show in AxisVM again to colour the members there by what is shown now.");
        }

        // ------------------------------------------------------------------
        // 3D: the deflected shape, coloured by utilisation
        // ------------------------------------------------------------------

        private Scene3 scene;
        private bool sceneShown;
        private static System.Windows.Media.Color Wpf(Color c) { return System.Windows.Media.Color.FromRgb(c.R, c.G, c.B); }
        private static readonly string[] FrequencyNames = { "f1 under 4.5 Hz", "4.5 to 8 Hz", "8 to 12 Hz", "over 12 Hz" }; private static readonly int[] FrequencyRgb = { TimberSlsBackend.OverRgb, 0xF07B16, 0x8CC63E, 0x1E9E4A }, LevelRgb = { 0x0F7A3B, 0x2FA24F, 0x7DBB42, 0xC3C934, 0xF2C80F, 0xF5A21B, 0xEB7A1F, 0xD9541E };
        private static Color Rgb(int c) { return Color.FromArgb(c >> 16 & 255, c >> 8 & 255, c & 255); }

        private void ShowSpans()
        {
            int by = Shows == 2 ? vibBy.SelectedIndex : 0; bool many = lines.Count > ManySpans; Func<double, System.Windows.Media.Color> paint = uc => Wpf(SlsColours.Of(uc)); SortedDictionary<int, KeyValuePair<Color, string>> keys = new SortedDictionary<int, KeyValuePair<Color, string>>();
            scene = new Scene3(); if (by == 0) { scene.ScaleTitle = Shows == 2 ? "Vibration, utilisation" : Shows == 1 ? "Deflection, utilisation" : "Utilisation"; scene.ScaleMin = 0; scene.ScaleMax = 1; scene.Paint = paint; scene.Over = Wpf(Rgb(TimberSlsBackend.OverRgb)); scene.OverName = "over 1.0"; }
            // The largest deflection is drawn as 6 % of the longest span.
            double top = 0, longest = lines.Select(l => l.R.Span.Length).DefaultIfEmpty(1).Max(); Dictionary<Line, double[]> shapes = new Dictionary<Line, double[]>();
            if (Shows != 2) foreach (Line l in lines) { SlsCombination c = l.Gov == null || l.R.Error != null ? null : ComboFor(l.R, l.Gov.Combination); if (c == null) continue; double[] w = shapes[l] = TimberSlsMath.Evaluate(l.R.Defl, c, l.Gov.Row.Quantity, l.R.Kdef, l.R.Settings.PrecamberMm); top = Math.Max(top, w.Max(v => Math.Abs(v))); }
            double scale = top > 0 ? 0.06 * longest / top : 0; // m per mm
            SamePlace(); int hidden = 0;
            foreach (Line l in lines)
            {
                if (l.Behind != null) { hidden++; continue; }
                SpanResult r = l.R; SpanInfo s = r.Span; Bar3 b = BarOf(s); b.Least = l.Thick; string also = string.Join("", lines.Where(o => o.Behind == l).Take(4).Select(o => "\nin the same place: " + o.R.Span.Label + ", " + (double.IsNaN(o.Shown) ? "not checked" : F(o.Shown, 2)))); b.Tip = s.Group + " " + s.Label + "\n" + s.Material + " " + s.Section + "\n" + (r.Error ?? "Utilisation " + F(l.Uc, 2)) + (double.IsNaN(l.F1) ? "" : "\nf1 = " + F(l.F1, 1) + " Hz, " + r.VibNote) + also; double[] w;
                if (shapes.TryGetValue(l, out w))
                {
                    double[] x = r.Defl.X, use = Along(l) ?? x.Select(q => l.Shown).ToArray(); Vec along = (s.End - s.Start).Unit, down = new Vec(0, 0, -1); down = down - down.Dot(along) * along; List<double> values = new List<double>(); b.Path.Clear(); int step = many ? Math.Max(1, (int)Math.Ceiling((x.Length - 1) / 8.0)) : 1;
                    for (int i = 0; i < x.Length; i += i + step < x.Length || i == x.Length - 1 ? step : x.Length - 1 - i) { double worst = use[i]; for (int k = Math.Max(0, i - step + 1); k < Math.Min(x.Length, i + step); k++) worst = Math.Max(worst, use[k]); b.Path.Add(P(s.PointAt(s.GeoX(x[i])) + (w[i] * scale) * down)); values.Add(worst); }
                    b.Values = values.ToArray(); if (!many) scene.Bars.Add(new Bar3(-1000 - s.Index, P(s.Start), P(s.End)) { Context = true });
                }
                else if (by == 0 || double.IsNaN(l.F1)) { if (double.IsNaN(l.Shown)) { b.Colour = Scene3.Quiet; keys[99] = new KeyValuePair<Color, string>(Color.FromArgb(0xB4, 0xBF, 0xCB), "not checked"); } else b.Values = new[] { l.Shown, l.Shown }; }
                else
                {
                    int k = by == 1 ? l.F1 < 4.5 ? 0 : l.F1 < 8 ? 1 : l.F1 < 12 ? 2 : 3 : r.Vib25 == null ? 90 : r.Vib25.AchievedLevel < 0 ? 8 : r.Vib25.AchievedLevel; Color c = by == 1 ? Rgb(FrequencyRgb[k]) : k == 90 ? Color.FromArgb(0xB4, 0xBF, 0xCB) : k == 8 ? Rgb(TimberSlsBackend.OverRgb) : Rgb(LevelRgb[k]); b.Colour = Wpf(c); keys[k] = new KeyValuePair<Color, string>(c, by == 1 ? FrequencyNames[k] : k == 90 ? "the 2004 method has no levels" : k == 8 ? "no level" : "level " + TimberSlsMath.Levels[k]);
                }
                scene.Bars.Add(b); if (st.Display.Labels && lines.Count <= 60 && !double.IsNaN(l.Shown)) scene.Marks.Add(new Mark3 { At = b.Path[b.Path.Count / 2], Sign = Sign3.Dot, Colour = b.Values == null ? b.Colour : paint(l.Shown), Label = by == 1 ? F(l.F1, 1) + " Hz" : by == 2 && r.Vib25 != null ? r.Vib25.AchievedLevel < 0 ? "none" : TimberSlsMath.Levels[r.Vib25.AchievedLevel] : F(l.Shown, 2) });
            }
            if (hidden > 0) scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Dark, hidden + (hidden == 1 ? " beam lies" : " beams lie") + " in the same place as a worse one, which is shown")); foreach (KeyValuePair<Color, string> k in keys.Values) scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Wpf(k.Key), k.Value)); if (scale > 0) scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Quiet, "deflection drawn " + F(scale * 1000, 0) + " times"));
            view.Show(scene, sceneShown); sceneShown = true; Rings();
        }

        /// <summary>Beams in the same place: only the one with the highest value is drawn. A short worse one inside a longer beam is drawn thick enough to cover it.</summary>
        private void SamePlace()
        {
            const double near = 0.05; foreach (Line l in lines) { l.Behind = null; l.Thick = 0; } Func<Line, double> value = l => double.IsNaN(l.Shown) ? -1 : l.Shown; Func<Line, double> thick = l => { Bar3 b = BarOf(l.R.Span); return Math.Max(b.Width, b.Depth); };
            // by height, so that every beam is compared with those of its own storey only
            List<Line> all = lines.OrderBy(l => Math.Min(l.R.Span.Start.Z, l.R.Span.End.Z)).ToList();
            for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++)
            {
                SpanInfo a = all[i].R.Span, b = all[j].R.Span; if (Math.Min(b.Start.Z, b.End.Z) > Math.Max(a.Start.Z, a.End.Z) + near) { if (Math.Abs(a.Start.Z - a.End.Z) < near) break; continue; }
                Line lng = a.Length >= b.Length ? all[i] : all[j], shrt = a.Length >= b.Length ? all[j] : all[i]; if (!Lies(shrt.R.Span.Start, lng.R.Span, near) || !Lies(shrt.R.Span.End, lng.R.Span, near)) continue;
                bool same = lng.R.Span.Length - shrt.R.Span.Length < 2 * near; if (value(shrt) <= value(lng)) { if (shrt.Behind == null) shrt.Behind = lng; } else if (same) { if (lng.Behind == null) lng.Behind = shrt; } else shrt.Thick = Math.Max(shrt.Thick, thick(lng) * 1.1);
            }
            foreach (Line l in lines) while (l.Behind != null && l.Behind.Behind != null && l.Behind.Behind != l) l.Behind = l.Behind.Behind;
        }
        private static bool Lies(Vec p, SpanInfo s, double near) { Vec t = (s.End - s.Start).Unit, d = p - s.Start; double x = d.Dot(t); if (x < -near || x > s.Length + near) return false; Vec off = d - x * t; return off.Dot(off) < near * near; }

        private static Point3D P(Vec v) { return new Point3D(v.X, v.Y, v.Z); }

        /// <summary>A ring at both ends of the chosen beams; their colours stay readable.</summary>
        private void Rings()
        {
            if (scene == null) return; scene.Marks.RemoveAll(m => m.Sign == Sign3.Hinge); foreach (Line l in resultTable.Chosen.Take(60)) foreach (Vec end in new[] { l.R.Span.Start, l.R.Span.End }) scene.Marks.Add(new Mark3 { At = P(end), Sign = Sign3.Hinge, Colour = Scene3.Dark }); view.Again();
        }

        private void ShowSelected()
        {
            string none = run == null ? "Run the check first." : "Choose a beam in the table or in the 3D view."; if (resultTable == null) return; SpanResult r = run == null ? null : resultTable.Chosen.Select(l => l.R).FirstOrDefault(); Rings();
            if (r == null) { diagram.SetData(null, null, null, null); vibPicture.Set(null, "", none); calc.Set(null, none); details.Text = ""; return; } RowResult gov; List<RowResult> rows = RowsFor(r, out gov);
            switch (spanTabs.SelectedIndex)   // only the page that is open
            {
                case 1: vibPicture.Set(r, run.Settings.Vibration.ShortLimits(), none); break;
                case 2: calc.Set(TimberSlsReport.One(run, r, Shows == 2), none); break;
                case 3: details.Text = Details(r, rows); details.Select(0, 0); break;
                default: diagram.SetData(r, gov != null ? ComboFor(r, gov.Combination) : comboBox.SelectedIndex > 0 ? ComboFor(r, (string)comboBox.SelectedItem) : run.Combinations.Count > 0 ? ComboFor(r, run.Combinations[0].Name) : null, gov, run.Cases); break;
            }
        }

        private string Details(SpanResult r, List<RowResult> rows)
        {
            SpanInfo s = r.Span;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(s.Group + "  " + s.Label + "   lines " + string.Join(", ", s.Lines));
            sb.AppendLine("Checked as: " + r.Reference + "  (type " + r.Type + "),  l = " + F(s.Length, 3) + " m,  l_rep = " + F(r.LRep, 3) + " m");
            if (r.Candidates.Count > 1)
            {
                sb.AppendLine("References tried (critical one used):");
                foreach (string cand in r.Candidates) sb.AppendLine("  " + cand);
            }
            sb.AppendLine("Material " + s.Material + ",  section " + s.Section + ",  E = " + F(s.E / 1e6, 0) + " N/mm²,  Iy = " + TimberSlsMath.Sig(s.Iy * 1e12) + " mm⁴" +
                (s.IsTimber ? "" : "   (not timber)"));
            if (r.Deck != null) sb.AppendLine("Boards: EI " + F(r.Deck.Joist / 1e9, 0) + " -> " + F(r.Deck.Together / 1e9, 0) + " kNm²,  " + r.DeckNote + ",  EN 1995-1-1 Annex B" + (double.IsNaN(r.Deck.GammaTop) ? "" : ",  γ above " + F(r.Deck.GammaTop, 2)) + (double.IsNaN(r.Deck.GammaBottom) ? "" : ",  γ below " + F(r.Deck.GammaBottom, 2)));
            sb.AppendLine("kdef = " + F(r.Kdef, 2) + " (" + r.KdefNote + "),  creep model " + r.Settings.CreepModel + ",  precamber w_c = " + F(r.Settings.PrecamberMm, 1) + " mm");
            if (r.Error != null) { sb.AppendLine(); sb.AppendLine("ERROR: " + r.Error); return sb.ToString(); }
            sb.AppendLine();
            sb.AppendLine("Deflection checks (" + (comboBox.SelectedIndex <= 0 ? "governing combination per row" : "combination " + comboBox.SelectedItem) + "):");
            foreach (RowResult rr in rows)
                sb.AppendLine("  " + rr.Row.Describe().PadRight(42) + "  w = " + F(rr.W, 2).PadLeft(7) + " mm at x = " + F(rr.X, 2) + " m   limit " +
                    F(rr.Limit, 2).PadLeft(7) + " mm   UC " + F(rr.Uc, 2) + "   [" + rr.Combination + "]");
            sb.AppendLine();
            sb.AppendLine("Instantaneous deflection per load case (relative, max |w|):");
            foreach (var kv in r.Defl.W)
            {
                string name = run.Cases.ContainsKey(kv.Key) ? run.Cases[kv.Key].Name : "#" + kv.Key;
                int k = TimberSlsMath.ArgMaxAbs(kv.Value);
                sb.AppendLine("  " + name.PadRight(30) + F(kv.Value[k], 3).PadLeft(9) + " mm at x = " + F(r.Defl.X[k], 2) + " m");
            }
            if (r.Vib04 != null || r.Vib25 != null)
            {
                sb.AppendLine();
                sb.AppendLine("Vibration:  floor field " + r.VibField);
                foreach (string l in (r.Vib04 != null ? r.Vib04.Lines : r.Vib25.Lines)) sb.AppendLine("  " + l);
                if (r.Vib25 != null)
                {
                    sb.Append("  Levels:");
                    for (int k = 0; k < 8; k++) sb.Append("  " + TimberSlsMath.Levels[k] + (r.Vib25.Pass[k] ? " ✔" : " ✘"));
                    sb.AppendLine();
                }
            }
            else if (!string.IsNullOrEmpty(r.VibNote)) { sb.AppendLine(); sb.AppendLine("Vibration: " + r.VibNote); }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Output
        // ------------------------------------------------------------------

        /// <summary>Draws the colours into AxisVM.</summary>
        private void ShowOverlay()
        {
            if (run == null || lines.Count == 0) { SetStatus("Run the check first."); return; } Cursor = Cursors.WaitCursor; string err;
            try { err = backend.ShowOverlay(Pieces(), Uses().Select(kv => new KeyValuePair<SpanInfo, string>(kv.Key, double.IsNaN(kv.Value) ? "-" : F(kv.Value, 2))).ToList(), st.Display); } finally { Cursor = Cursors.Default; } drawn = err == null; SetStatus(err ?? "The members are coloured in AxisVM, on a drawing layer that goes when you close this window.");
        }
        /// <summary>The switch: hides and shows the layer that is there, and draws it only when it is not up to date.</summary>
        private void Colour(bool on)
        {
            if (run == null) return; if (on) { if (!drawn || !backend.OverlayVisible(true)) ShowOverlay(); else SetStatus("The colours are shown in AxisVM."); return; } if (!backend.OverlayVisible(false)) { backend.HideOverlay(); drawn = false; } SetStatus("The colours are hidden in AxisVM.");
        }

        private void SelectCurrent()
        {
            if (run == null) return; List<SpanInfo> c = resultTable.Chosen.Select(l => l.R.Span).ToList(); SelectInAxis(c.Count > 0 ? c : lines.Where(l => l.Uc > 1).Select(l => l.R.Span).ToList());
        }

        /// <summary>Vibration key values of a span for the table: method, f1, stiffness, response, level.</summary>
        private static string[] VibCells(SpanResult r)
        {
            if (r.Vib04 != null)
                return new[] { "EC5:2004", F(r.Vib04.F1, 3), "a = " + F(r.Vib04.A, 3) + " mm/kN (lim " + F(r.Vib04.ALim, 3) + ")",
                    "v = " + TimberSlsMath.Sig(r.Vib04.V) + " (lim " + TimberSlsMath.Sig(r.Vib04.VLim) + ")", r.Vib04.F1Above8 ? "f1 > 8 Hz" : "f1 ≤ 8 Hz", F(r.VibUc, 3) };
            if (r.Vib25 != null)
                return new[] { "EN 1995-1-1:2025", F(r.Vib25.F1, 3), "w_1kN = " + F(r.Vib25.W1kN, 3) + " mm",
                    "v_rms = " + TimberSlsMath.Sig(r.Vib25.VRms) + " m/s, a_rms = " + TimberSlsMath.Sig(r.Vib25.ARms) + " m/s²",
                    "achieved " + (r.Vib25.AchievedLevel < 0 ? "none" : TimberSlsMath.Levels[r.Vib25.AchievedLevel]) + ", governing " + r.Vib25.Governing, F(r.VibUc, 3) };
            return new[] { "", "", "", "", r.VibNote ?? "", "" };
        }

        private string StatusOf(SpanResult r, RowResult gov)
        {
            if (r.Error != null) return "Error";
            double uc = Math.Max(gov == null ? 0 : gov.Uc, double.IsNaN(r.VibUc) ? 0 : r.VibUc);
            if (uc > 1) return "Fails";
            return r.Status == "f1 ≤ 8 Hz" ? "f1 ≤ 8 Hz" : "OK";
        }

        /// <summary>One row per span and limit row (CSV / clipboard), with the governing values and the vibration summary.</summary>
        private string Table(char sep)
        {
            StringBuilder sb = new StringBuilder();
            Func<string, string> q = v => { v = v ?? ""; return sep == ',' && (v.Contains(",") || v.Contains("\"") || v.Contains("\n")) ? "\"" + v.Replace("\"", "\"\"") + "\"" : v; };
            sb.AppendLine(string.Join(sep.ToString(), new[] { "Group", "Span", "Lines", "l [m]", "l_rep [m]", "Checked as", "Type", "Material", "Section", "kdef", "kdef source",
                "Check", "Combination", "w [mm]", "x [m]", "Limit [mm]", "UC check", "Governing row", "UC deflection",
                "Vibration method", "f1 [Hz]", "Stiffness", "Response", "Vibration result", "UC vibration", "UC", "Status" }.Select(q)));
            foreach (SpanResult r in run.Spans)
            {
                RowResult gov;
                List<RowResult> rows = RowsFor(r, out gov);
                string[] vib = VibCells(r);
                double uc = r.Error != null ? double.NaN : Math.Max(gov == null ? 0 : gov.Uc, double.IsNaN(r.VibUc) ? 0 : r.VibUc);
                if (rows.Count == 0) rows = new List<RowResult> { null };
                foreach (RowResult rr in rows)
                {
                    SpanInfo s = r.Span;
                    List<string> cells = new List<string>
                    {
                        s.Group, s.Label, string.Join(" ", s.Lines), F(s.Length, 3), F(r.LRep, 3), r.Reference, r.Type.ToString(), s.Material, s.Section, F(r.Kdef, 2), r.KdefNote,
                        rr == null ? (r.Error ?? "") : rr.Row.Describe(), rr == null ? "" : rr.Combination, rr == null ? "" : F(rr.W, 3), rr == null ? "" : F(rr.X, 3),
                        rr == null ? "" : F(rr.Limit, 3), rr == null ? "" : F(rr.Uc, 3), rr != null && rr == gov ? "yes" : "", gov == null ? "" : F(gov.Uc, 3)
                    };
                    cells.AddRange(vib);
                    cells.Add(F(uc, 3));
                    cells.Add(StatusOf(r, gov));
                    sb.AppendLine(string.Join(sep.ToString(), cells.Select(q)));
                }
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Report
        // ------------------------------------------------------------------

        /// <summary>The report of the last check, with the 3D view as it is turned now.</summary>
        internal ReportPaper Paper(bool every) { return TimberSlsReport.Build(run, every, backend.ModelPath, view.Scene != null ? ReportPaper.Shot(view) : null); }

        private string ReportHtml() { return Paper(true).Html(); }

        private void ExportReport()
        {
            if (run == null || run.Spans.Count == 0) { SetStatus("Run the check first."); return; }
            using (ReportForm w = new ReportForm(ModelScene.Icon("TimberSls"), ReportForm.NameFor(backend.ModelPath, "timber-sls"), run.Spans.Count > 1 ? "span" : null, Paper)) w.ShowDialog(this);
        }

        private void ExportCsv()
        {
            if (run == null) return;
            using (SaveFileDialog d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = (string.IsNullOrEmpty(backend.ModelPath) ? "timber-sls" : Path.GetFileNameWithoutExtension(backend.ModelPath) + "-timber-sls") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, Table(','), new UTF8Encoding(true));
                    SetStatus("Exported " + d.FileName);
                }
                catch (Exception ex) { Say("The file could not be written", ex.Message, Tone.Bad); }
            }
        }

        private void CopyTable()
        {
            if (run == null) return;
            try { Clipboard.SetText(Table('\t')); SetStatus("Table copied (paste into Excel)."); }
            catch (Exception ex) { SetStatus("Copy failed: " + ex.Message); }
        }
    }
}
