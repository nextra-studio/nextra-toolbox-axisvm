using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>
    /// Result window of the Connection Load Extractor (modeless):
    ///  - "Summary": Max+ / Min- over all reported ends for each of the six components (12 rows);
    ///  - one tab per component (Fx .. Mz or N .. Mz): Max+ / Min- per member end, plus the "All ends" rows;
    ///  - "All": every member end x combination;
    ///  - "Checks": the self-checks.
    /// Every critical row carries the full concurrent vector of its combination. CSV / clipboard export and a
    /// button that selects the corresponding nodes and lines in AxisVM for a visual check.
    /// The panel on the right switches the coordinate system / custom angles: every table is recomputed from the
    /// loads already read (no new AxisVM call), and the axis triad on the model follows when it is shown.
    /// </summary>
    internal class ConnectionLoadResultForm : KitForm
    {
        private readonly ExtractionResult result;
        private readonly Action<IEnumerable<int>, IEnumerable<int>> selectInModel; // (nodes, lines)
        private readonly Func<ForceAxes, CustomAxes, string> showAxes;            // null = no model to draw on
        private readonly Action hideAxes;
        private bool axesShown;

        private KitTabs tabs;
        private AxesPicker axes;
        private KitButton btnShowAxes;
        private Segment radForces, radMoments;
        private Words rowTitle;
        private View3D view;
        private readonly Timer recomputeTimer = new Timer { Interval = 300 };

        /// <summary>What a tab shows: its grid (null for Checks) and the text it copies.</summary>
        private class TabContent
        {
            public DataGridView Grid;
            public Func<string> CopyText;
        }
        private readonly Dictionary<TabPage, TabContent> content = new Dictionary<TabPage, TabContent>();

        // Highlight colours: governing over all ends, and rows that are critical for their own end
        private static readonly Color OverallColour = Color.FromArgb(0xFF, 0xF1, 0xCC);
        private static readonly Color CriticalColour = Color.FromArgb(0xFF, 0xFA, 0xEC);

        // Column layout of the critical tables (Summary, component tabs, critical export)
        private const int ColValue = 8;        // the critical value
        private const int ColFirstComp = 9;    // first of the six concurrent components

        public ConnectionLoadResultForm(ExtractionResult result, Action<IEnumerable<int>, IEnumerable<int>> selectInModel)
            : this(result, selectInModel, null, null, false) { }

        public ConnectionLoadResultForm(ExtractionResult result, Action<IEnumerable<int>, IEnumerable<int>> selectInModel,
            Func<ForceAxes, CustomAxes, string> showAxes, Action hideAxes, bool axesShown)
            : base(ModelScene.Icon("ConnectionLoadExtractor"), "Connection loads", "The governing loads of every member end, with the other five components that act at the same time.", 0, 0)
        {
            this.result = result;
            this.selectInModel = selectInModel;
            this.showAxes = showAxes;
            this.hideAxes = hideAxes;
            InitializeComponent();

            // The dialog had the triad on: redraw it for the final choice once the window is up
            if (axesShown && showAxes != null) Shown += delegate { ToggleAxes(); };
            FormClosed += delegate
            {
                recomputeTimer.Stop();
                if (this.axesShown) hideAxes();
            };
        }

        private void InitializeComponent()
        {
            // Top: the connection in 3D with the loads of the chosen row, and beside it the axes. Below: the tables.
            SplitContainer split = new SplitContainer { Orientation = Orientation.Horizontal, BackColor = Kit.Line, SplitterWidth = Kit.S(5) };
            FillWith(split, new Size(1240, 800));
            Stack.Show(Ok, false); Cancel.Text = "Close";
            MinimumSize = new Size(Kit.S(900), Kit.S(560));
            split.Panel1.BackColor = split.Panel2.BackColor = Kit.Paper;
            split.SplitterDistance = split.Height * 52 / 100;

            tabs = new KitTabs();
            tabs.SelectedIndexChanged += delegate { ShowRow(); };
            split.Panel2.Padding = new Padding(Kit.S(12), Kit.S(4), Kit.S(12), 0);
            split.Panel2.Controls.Add(tabs);

            view = new View3D(300) { Dock = DockStyle.Fill };
            view.Picked += delegate(int line) { PickLine(line); };
            Stack side = new Stack { Dock = DockStyle.Right, Width = Kit.S(330), Padding = new Padding(Kit.S(16), Kit.S(14), Kit.S(16), 0), BackColor = Kit.Paper };
            rowTitle = side.Put(new Words("", Kit.Text(14f, true), Kit.Ink));
            radForces = new Segment("Forces") { Checked = true }; radMoments = new Segment("Moments");
            side.Put(new Columns(2, radForces, radMoments));
            radForces.CheckedChanged += delegate { ShowRow(); };
            side.Put(new Words("Directions", Kit.Strong, Kit.Ink));
            axes = side.Put(new AxesPicker());
            axes.Set(result.Axes, result.Custom);
            axes.Changed += delegate { recomputeTimer.Stop(); if (axes.Valid) recomputeTimer.Start(); };
            btnShowAxes = new KitButton("Show in AxisVM", Look.Quiet) { Enabled = showAxes != null };
            btnShowAxes.Click += delegate { ToggleAxes(); };
            side.Put(new ButtonRow(btnShowAxes));
            split.Panel1.Controls.Add(view); split.Panel1.Controls.Add(side); view.BringToFront();
            recomputeTimer.Tick += delegate { recomputeTimer.Stop(); ApplyAxes(); };

            BuildTabs();

            AddButton("Export all", delegate { FlushAxes(); SaveCsv("Connection loads all.csv", WithAxes(AllHeader()), WithAxes(AllRows())); });
            AddButton("Export governing", delegate { FlushAxes(); SaveCsv("Connection loads governing.csv", WithAxes(CriticalHeader()), WithAxes(CriticalRows(result.Critical))); });
            AddButton("Copy table", delegate { FlushAxes(); CopyActiveTab(); });
            AddButton("Select in AxisVM", delegate { SelectFromActiveTab(); });
            Chip = Kit.Count(result.Ends.Count, "member end", "member ends");
            Outcome = "Loads are what each member puts on the node. Click a row or a member to see it.";

            // The window is modeless: a button's DialogResult only closes MODAL forms, so close explicitly.
            // Esc closes too (handled here because AxisVM's message loop does not do dialog-key processing).
            Cancel.Click += delegate { Close(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            Shown += delegate { ShowRow(); };
        }

        private void AddButton(string text, Action click)
        {
            KitButton b = new KitButton(text, Look.Quiet);
            b.Click += delegate { click(); };
            AddFooterButton(b);
        }

        // ------------------------------------------------------------------
        // 3D: the row the user looks at
        // ------------------------------------------------------------------

        private DataGridView ActiveGrid
        {
            get { TabContent tc; return tabs.SelectedTab != null && content.TryGetValue(tabs.SelectedTab, out tc) ? tc.Grid : null; }
        }

        private void PickLine(int line)
        {
            DataGridView grid = ActiveGrid;
            if (grid == null) return;
            foreach (DataGridViewRow r in grid.Rows)
            {
                EndLoadRow row = r.Tag as EndLoadRow;
                if (row == null || row.End.LineId != line) continue;
                grid.ClearSelection(); r.Selected = true; KitGrid.Reveal(r);
                return;
            }
        }

        private bool sceneShown;
        /// <summary>Arrows for the highlighted row, or for the first one of the table.</summary>
        private void ShowRow()
        {
            if (view == null || IsDisposed) return;
            DataGridView grid = ActiveGrid; EndLoadRow row = null;
            if (grid != null)
            {
                foreach (DataGridViewRow r in grid.SelectedRows) if (r.Tag is EndLoadRow) row = (EndLoadRow)r.Tag;
                if (row == null) foreach (DataGridViewRow r in grid.Rows) if (r.Tag is EndLoadRow) { row = (EndLoadRow)r.Tag; break; }
            }
            Scene3 scene = ConnectionScene.Members(result.Ends);
            if (row != null)
            {
                rowTitle.Text = "Node " + row.End.NodeId + ", line " + row.End.LineId + "\n" + row.ComboName;
                ConnectionScene.AddLoads(scene, row, result.Axes, result.Custom, radMoments.Checked);
                foreach (Bar3 b in scene.Bars) if (b.Id == row.End.LineId) b.Colour = Scene3.Dark;
            }
            view.Show(scene, sceneShown); sceneShown = true;
        }

        /// <summary>(Re)fills every tab for the current axes, keeping the tab the user is on.</summary>
        private void BuildTabs()
        {
            int selected = tabs.SelectedIndex;
            tabs.SuspendLayout();
            foreach (TabPage p in tabs.TabPages.Cast<TabPage>().ToList()) { tabs.TabPages.Remove(p); p.Dispose(); }
            content.Clear();
            string[] names = ConnectionLoadMath.Names(result.Axes);

            // Summary first: Max+ / Min- of every component over all ends - the answer the user came for
            List<CriticalRow> overall = result.Critical.Where(c => c.End == null).OrderBy(c => c.Component).ThenBy(c => c.Kind).ToList();
            AddCriticalTab("Summary", overall);

            // One tab per component: per member end, then the governing "All ends" pair
            for (int c = 0; c < 6; c++)
            {
                int comp = c; // captured by the lambda below
                List<CriticalRow> rows = result.Critical.Where(x => x.Component == comp).ToList();
                AddCriticalTab(names[c], rows);
            }

            // Every member end x combination
            DataGridView gridAll = MakeGrid();
            Fill(gridAll, AllHeader(), AllRows(), 5, 10);
            StyleAll(gridAll);
            AddTab("All rows (" + result.All.Count + ")", gridAll,
                () => ConnectionLoadMath.ToDelimited(AllHeader(), AllRows(), '\t', false));

            // Checks as plain text so they can be read and copied in full
            int warnings = result.Checks.Count(c => c.StartsWith("⚠"));
            TextBox txtChecks = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = true,
                BorderStyle = BorderStyle.None, BackColor = Kit.Paper, Font = Kit.Body,
                Text = string.Join(Environment.NewLine + Environment.NewLine, result.Checks)
            };
            TabPage pChecks = new TabPage(warnings > 0 ? "Checks (" + warnings + " to look at)" : "Checks");
            pChecks.Controls.Add(txtChecks);
            tabs.TabPages.Add(pChecks);
            content[pChecks] = new TabContent { Grid = null, CopyText = () => string.Join(Environment.NewLine, result.Checks) };

            if (selected >= 0 && selected < tabs.TabCount) tabs.SelectedIndex = selected;
            tabs.ResumeLayout();
        }

        // ------------------------------------------------------------------
        // Axes: switch / rotate, and the triad on the model
        // ------------------------------------------------------------------

        /// <summary>Applies a pending axes change now, so an export or copy never mixes two systems.</summary>
        private void FlushAxes()
        {
            if (!recomputeTimer.Enabled) return;
            recomputeTimer.Stop();
            ApplyAxes();
        }

        private void ApplyAxes()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                ConnectionLoadExtractorFunction.Recompute(result, axes.System, axes.Custom);
                BuildTabs();
                ShowRow();
            }
            finally { Cursor = Cursors.Default; }
            if (axesShown) DrawAxes();
        }

        private void ToggleAxes()
        {
            if (axesShown)
            {
                hideAxes();
                axesShown = false;
                btnShowAxes.Text = "Show in AxisVM";
                return;
            }
            axesShown = true;
            btnShowAxes.Text = "Hide in AxisVM";
            DrawAxes();
        }

        private void DrawAxes()
        {
            string error = showAxes(result.Axes, result.Custom);
            if (error != null) Kit.Say(this, ModelScene.Icon("ConnectionLoadExtractor"), Text, "The axes could not be drawn", error, Tone.Warn);
        }

        /// <summary>Exports name the axes in a last column, so a saved file can never be misread.</summary>
        private List<string> WithAxes(List<string> header) { return header.Concat(new[] { "Axes" }).ToList(); }

        private IEnumerable<IList<string>> WithAxes(IEnumerable<IList<string>> rows)
        {
            // Materialised now: the save dialog that follows lets the axes change before the rows would be read
            string axes = result.AxesText;
            return rows.Select(r => (IList<string>)r.Concat(new[] { axes }).ToList()).ToList();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) recomputeTimer.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Adds a tab with a critical table for the given rows.</summary>
        private void AddCriticalTab(string title, List<CriticalRow> rows)
        {
            DataGridView grid = MakeGrid();
            Fill(grid, CriticalHeader(), CriticalRows(rows), ColValue, ColFirstComp + 5);
            StyleCritical(grid, rows);
            AddTab(title, grid, () => ConnectionLoadMath.ToDelimited(CriticalHeader(), CriticalRows(rows), '\t', false));
        }

        private void AddTab(string title, DataGridView grid, Func<string> copyText)
        {
            TabPage page = new TabPage(title);
            page.Controls.Add(grid);
            tabs.TabPages.Add(page);
            grid.ClearSelection();
            grid.SelectionChanged += delegate { ShowRow(); };
            content[page] = new TabContent { Grid = grid, CopyText = copyText };
        }

        // ------------------------------------------------------------------
        // Table content (shared by the grids and the exports)
        // ------------------------------------------------------------------

        /// <summary>Column titles of the six components with units, e.g. "Fy [kN]".</summary>
        private string[] ComponentHeaders()
        {
            string[] names = ConnectionLoadMath.Names(result.Axes);
            return Enumerable.Range(0, 6).Select(i => names[i] + " [" + ConnectionLoadMath.Unit(i) + "]").ToArray();
        }

        private List<string> AllHeader()
        {
            List<string> h = new List<string> { "Node", "Line", "Member", "End", "Combination" };
            h.AddRange(ComponentHeaders());
            return h;
        }

        private IEnumerable<IList<string>> AllRows()
        {
            foreach (EndLoadRow r in result.All)
            {
                List<string> row = new List<string> { r.End.NodeId.ToString(), r.End.LineId.ToString(), r.End.MemberId.ToString(), r.End.EndLabel, r.ComboName };
                row.AddRange(r.In(result.Axes).Select(ConnectionLoadMath.Num));
                yield return row;
            }
        }

        /// <summary>Header of every critical table; the column indices match ColValue / ColFirstComp.</summary>
        private List<string> CriticalHeader()
        {
            List<string> h = new List<string> { "Component", "Criterion", "Scope", "Node", "Line", "Member", "End", "Combination", "Value [kN / kNm]" };
            h.AddRange(ComponentHeaders());
            h.Add("Note");
            return h;
        }

        private IEnumerable<IList<string>> CriticalRows(IEnumerable<CriticalRow> rows)
        {
            string[] names = ConnectionLoadMath.Names(result.Axes);
            foreach (CriticalRow cr in rows)
            {
                EndLoadRow r = cr.Row;
                double[] v = r.In(result.Axes);
                List<string> row = new List<string>
                {
                    names[cr.Component],
                    cr.Kind == CriticalKind.MaxPositive ? "Largest" : "Smallest",
                    cr.End == null ? "All ends" : "Member end",
                    r.End.NodeId.ToString(), r.End.LineId.ToString(), r.End.MemberId.ToString(), r.End.EndLabel, r.ComboName,
                    ConnectionLoadMath.Num(v[cr.Component])
                };
                row.AddRange(v.Select(ConnectionLoadMath.Num)); // the full concurrent vector
                row.Add(cr.SignMatches ? "" : cr.Kind == CriticalKind.MaxPositive ? "no positive value" : "no negative value");
                yield return row;
            }
        }

        // ------------------------------------------------------------------
        // Grids
        // ------------------------------------------------------------------

        private static DataGridView MakeGrid()
        {
            return KitGrid.Style(new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
            });
        }

        /// <summary>Puts a header and string rows into a grid; columns firstNum..lastNum are right-aligned numbers.</summary>
        private static void Fill(DataGridView grid, IList<string> header, IEnumerable<IList<string>> rows, int firstNum, int lastNum)
        {
            for (int i = 0; i < header.Count; i++)
            {
                // Not sortable: cells are text, so a sort would order "10" before "9"
                DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn { HeaderText = header[i], SortMode = DataGridViewColumnSortMode.NotSortable };
                if (i >= firstNum && i <= lastNum) col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                grid.Columns.Add(col);
            }
            foreach (IList<string> r in rows) grid.Rows.Add(r.Cast<object>().ToArray());
            grid.ClearSelection();
        }

        /// <summary>
        /// "All ends" rows bold and coloured, rows without the expected sign grey, the value column bold, and in
        /// each row the cell of the governing component bold so it stands out in the concurrent vector.
        /// </summary>
        private static void StyleCritical(DataGridView grid, List<CriticalRow> rows)
        {
            Font bold = Kit.Strong;
            for (int i = 0; i < rows.Count; i++)
            {
                DataGridViewRow row = grid.Rows[i];
                row.Tag = rows[i].Row; // used by "Select in model"
                if (rows[i].End == null) row.DefaultCellStyle.BackColor = OverallColour;
                if (!rows[i].SignMatches) row.DefaultCellStyle.ForeColor = Kit.Edge;
                row.Cells[ColFirstComp + rows[i].Component].Style.Font = bold;
            }
            grid.Columns[ColValue].DefaultCellStyle.Font = bold;
        }

        /// <summary>Rows that are critical (any component) for their own end get a light highlight, overall ones orange.</summary>
        private void StyleAll(DataGridView grid)
        {
            HashSet<EndLoadRow> critical = new HashSet<EndLoadRow>(result.Critical.Where(c => c.End != null && c.SignMatches).Select(c => c.Row));
            HashSet<EndLoadRow> overall = new HashSet<EndLoadRow>(result.Critical.Where(c => c.End == null && c.SignMatches).Select(c => c.Row));
            for (int i = 0; i < result.All.Count; i++)
            {
                DataGridViewRow row = grid.Rows[i];
                row.Tag = result.All[i];
                if (overall.Contains(result.All[i])) row.DefaultCellStyle.BackColor = OverallColour;
                else if (critical.Contains(result.All[i])) row.DefaultCellStyle.BackColor = CriticalColour;
            }
        }

        // ------------------------------------------------------------------
        // Actions
        // ------------------------------------------------------------------

        /// <summary>Writes a CSV the user picks a location for (';' separated, '.' decimals, "sep=;" first line).</summary>
        private void SaveCsv(string defaultName, IList<string> header, IEnumerable<IList<string>> rows)
        {
            using (SaveFileDialog dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = defaultName, OverwritePrompt = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    // UTF-8 with BOM so Excel shows "−" and other non-ASCII names correctly
                    File.WriteAllText(dlg.FileName, ConnectionLoadMath.ToDelimited(header, rows, ';', true), new UTF8Encoding(true));
                }
                catch (Exception ex)
                {
                    Kit.Say(this, ModelScene.Icon("ConnectionLoadExtractor"), Text, "The file could not be written", ex.Message, Tone.Bad);
                }
            }
        }

        /// <summary>Copies the visible tab as tab-separated text (pastes straight into Excel).</summary>
        private void CopyActiveTab()
        {
            TabContent tc;
            if (tabs.SelectedTab == null || !content.TryGetValue(tabs.SelectedTab, out tc)) return;
            try { Clipboard.SetText(tc.CopyText()); } catch { }
        }

        /// <summary>
        /// Selects in AxisVM the node + line of the highlighted grid rows; with nothing highlighted, every
        /// target node and every line that has a reported end.
        /// </summary>
        private void SelectFromActiveTab()
        {
            TabContent tc;
            DataGridView grid = tabs.SelectedTab != null && content.TryGetValue(tabs.SelectedTab, out tc) ? tc.Grid : null;
            List<EndLoadRow> picked = grid == null ? new List<EndLoadRow>()
                : grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as EndLoadRow).Where(r => r != null).ToList();

            IEnumerable<int> nodes, lines;
            if (picked.Count > 0)
            {
                nodes = picked.Select(r => r.End.NodeId);
                lines = picked.Select(r => r.End.LineId);
            }
            else
            {
                nodes = result.TargetNodeIds;
                lines = result.All.Select(r => r.End.LineId);
            }
            selectInModel(nodes.ToList(), lines.ToList());
        }
    }
}
