using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Windows.Media.Media3D;
using Nextra.Ui;

namespace Nextra.Results
{
    /// <summary>What the window shows now: the rows that pass the filter and the one component that is coloured.</summary>
    internal sealed class ResultView
    {
        public ResultTable Table;
        public List<ResultRow> Rows = new List<ResultRow>();
        public int Component;
        public double Min, Max;
        public ResultComponent Value { get { return Table.Kind.Components[Component]; } }
        public string Title { get { return Table.Kind.Name + ", " + Value.Name + " [" + Value.Unit + "], " + Table.Case.Title; } }
    }

    /// <summary>What the program around the window can do with it. Leave out what it cannot.</summary>
    internal sealed class ResultHost
    {
        public string Program = "";
        /// <summary>Selects these elements in the program's own model.</summary>
        public Action<List<ResultElement>> Select;
        /// <summary>True when the element is selected in the program's own model.</summary>
        public Func<List<ResultElement>, HashSet<ResultElement>> Selected;
        /// <summary>Colours the program's own model; null takes the colours away.</summary>
        public Action<ResultView> Paint;
        /// <summary>One more button: its text, and what it does (it returns the sentence to show).</summary>
        public string MoreText;
        public Func<string> More;
    }

    /// <summary>
    /// Every result of the model in one window: choose the sort, the load case and the component; see it in 3D and in a table;
    /// filter, sort, copy, save as CSV. The same window in AxisVM (live) and in Rhino (from the results file).
    /// </summary>
    internal sealed class ResultsForm : KitForm
    {
        private readonly IResultSource source; private readonly ResultHost host;
        private readonly Picker kinds = new Picker(), cases = new Picker(), parts = new Picker(), places = new Picker();
        private readonly TextBox filter = new TextBox();
        private readonly Field placeField; private readonly Tick only, paint;
        private readonly Words highest, lowest; private readonly Notice notice;
        private readonly View3D view = new View3D(300) { Dock = DockStyle.Fill };
        private readonly DataGridView grid;
        private readonly Timer typing = new Timer { Interval = 250 };
        private ResultView now; private ResultKind shown; private bool filling; private int sortColumn = -1; private bool sortDown;
        private string[] heads = new string[0]; private int firstValue;
        private Dictionary<ResultRow, ResultCase> governing;
        private readonly Dictionary<int, ResultElement> byPick = new Dictionary<int, ResultElement>();

        private sealed class CaseChoice
        {
            public ResultCase Case; public string Text; public bool Largest; public Func<ResultCase, bool> Of;
            public override string ToString() { return Text; }
        }

        public ResultsForm(Image icon, IResultSource source, ResultHost host)
            : base(icon, "Results", "Choose a result, see it on the model and in the table. Click a member or a row to find it in both.", 0, 0)
        {
            this.source = source; this.host = host;
            SplitContainer split = new SplitContainer { Orientation = Orientation.Horizontal, BackColor = Kit.Line, SplitterWidth = Kit.S(5) };
            FillWith(split, new Size(1240, 820));
            Stack.Show(Ok, false); Cancel.Text = "Close"; Cancel.DialogResult = DialogResult.None;
            MinimumSize = new Size(Kit.S(900), Kit.S(600));
            split.Panel1.BackColor = split.Panel2.BackColor = Kit.Paper; split.SplitterDistance = split.Height * 58 / 100;

            Panel holder = new Panel { Dock = DockStyle.Right, Width = Kit.S(350), AutoScroll = true, BackColor = Kit.Paper };
            Stack side = new Stack { Dock = DockStyle.Top, Padding = new Padding(Kit.S(16), Kit.S(12), Kit.S(16), Kit.S(8)), BackColor = Kit.Paper };
            side.Put(new Field("Result", kinds, null, null, 78, 225)); side.Put(new Field("Load case", cases, null, null, 78, 225));
            side.Put(new Field("Value", parts, null, null, 78, 225)); placeField = side.Put(new Field("Face", places, null, null, 78, 225));
            side.Put(new Field("Find", filter, null, "A number, a type, a section or a material.", 78, 225));
            only = side.Put(new Tick("Only what is selected in " + host.Program, null)); paint = side.Put(new Tick("Colour the model in " + host.Program, null));
            highest = side.Put(new Words("", Kit.Body, Kit.Ink)); lowest = side.Put(new Words("", Kit.Body, Kit.Ink));
            notice = side.Put(new Notice("", Tone.Warn));
            Stack.Show(only, host.Selected != null); Stack.Show(paint, host.Paint != null);
            holder.Controls.Add(side);

            split.Panel1.Controls.Add(view); split.Panel1.Controls.Add(holder); view.BringToFront();
            grid = KitGrid.Style(new DataGridView
            {
                Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true, ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable
            });
            split.Panel2.Padding = new Padding(Kit.S(12), Kit.S(6), Kit.S(12), 0); split.Panel2.Controls.Add(grid);
            grid.CellValueNeeded += delegate(object s, DataGridViewCellValueEventArgs e) { if (now != null && e.RowIndex < now.Rows.Count) e.Value = Cell(now.Rows[e.RowIndex], e.ColumnIndex); };
            grid.ColumnHeaderMouseClick += delegate(object s, DataGridViewCellMouseEventArgs e) { sortDown = sortColumn == e.ColumnIndex && !sortDown; sortColumn = e.ColumnIndex; Sort(); Fill(); };
            grid.SelectionChanged += delegate { if (!filling) RowChosen(); };

            foreach (ResultKind k in source.Kinds) kinds.Items.Add(k.Name);
            foreach (CaseChoice c in Choices(source.Cases)) cases.Items.Add(c);
            kinds.SelectedIndexChanged += delegate { if (!filling) { FillParts(); Reload(); } };
            cases.SelectedIndexChanged += delegate { if (!filling) Reload(); };
            parts.SelectedIndexChanged += delegate { if (!filling) { if (Envelope) Reload(); else Repaint(); } };
            places.SelectedIndexChanged += delegate { if (!filling) Reload(); };
            filter.TextChanged += delegate { typing.Stop(); typing.Start(); }; typing.Tick += delegate { typing.Stop(); Reload(); };
            only.CheckedChanged += delegate { Reload(); }; paint.CheckedChanged += delegate { PaintHost(); };
            view.Picked += Picked;

            Button2("Save as CSV", SaveCsv); Button2("Copy table", CopyTable);
            if (host.Select != null) Button2("Select in " + host.Program, delegate { host.Select(Chosen()); });
            if (host.More != null) Button2(host.MoreText, delegate { Outcome = host.More(); });
            Cancel.Click += delegate { Close(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                if (e.Control && e.KeyCode == Keys.C && !filter.Focused) { CopyTable(); e.Handled = true; }
            };
            FormClosed += delegate { typing.Dispose(); if (host.Paint != null && paint.Checked) host.Paint(null); };
            Chip = source.Title;

            filling = true;
            if (kinds.Items.Count > 0) kinds.SelectedIndex = Math.Max(0, source.Kinds.FindIndex(k => k.Key == "line_forces"));
            if (cases.Items.Count > 0) cases.SelectedIndex = 0;
            filling = false;
            FillParts();
            Shown += delegate { Reload(); };
        }

        private void Button2(string text, Action click) { KitButton b = new KitButton(text, Look.Quiet); b.Click += delegate { click(); }; AddFooterButton(b); }

        /// <summary>Chooses a result by key, case name and component name (from a command, or for a picture).</summary>
        public void Show(string kind, string caseName, string component)
        {
            filling = true;
            int k = source.Kinds.FindIndex(x => x.Key == kind); if (k >= 0) kinds.SelectedIndex = k;
            for (int i = 0; i < cases.Items.Count; i++) if (string.Equals(cases.Items[i].ToString(), caseName, StringComparison.OrdinalIgnoreCase)) { cases.SelectedIndex = i; break; }
            filling = false;
            FillParts();
            for (int i = 0; i < parts.Items.Count; i++) if (((string)parts.Items[i]).StartsWith(component + " ", StringComparison.OrdinalIgnoreCase)) { parts.SelectedIndex = i; break; }
            Reload();
        }

        /// <summary>The single cases, then the largest and smallest of the sensible groups.</summary>
        private static List<CaseChoice> Choices(List<ResultCase> all)
        {
            List<CaseChoice> l = all.Select(c => new CaseChoice { Case = c, Text = c.Title }).ToList();
            foreach (bool nonlinear in new[] { false, true })
            {
                bool n = nonlinear; string tail = n ? " (nonlinear)" : "";
                List<ResultCase> of = all.Where(c => c.Nonlinear == n).ToList();
                Action<string, Func<ResultCase, bool>> add = (name, which) =>
                {
                    if (of.Count(which) < 2) return;
                    l.Add(new CaseChoice { Text = "Largest of " + name + tail, Largest = true, Of = c => c.Nonlinear == n && which(c) });
                    l.Add(new CaseChoice { Text = "Smallest of " + name + tail, Of = c => c.Nonlinear == n && which(c) });
                };
                add("ULS", c => c.Group == "ULS"); add("SLS", c => c.Group == "SLS"); add("all combinations", c => c.Combination); add("all load cases", c => !c.Combination);
            }
            return l;
        }

        private ResultKind Kind { get { return kinds.SelectedIndex < 0 ? null : source.Kinds[kinds.SelectedIndex]; } }
        private bool Envelope { get { CaseChoice c = cases.SelectedItem as CaseChoice; return c != null && c.Case == null; } }

        private static readonly Dictionary<string, int> Usual = new Dictionary<string, int>
        {
            { "displacements", 6 }, { "line_displacements", 6 }, { "line_forces", 4 }, { "line_stresses", 3 }, { "nodal_reactions", 2 }, { "line_reactions", 2 },
            { "surface_reactions", 2 }, { "edge_hinges", 2 }, { "surface_forces", 3 }, { "surface_stresses", 5 }
        };

        private void FillParts()
        {
            ResultKind k = Kind; if (k == null) return;
            filling = true;
            parts.Items.Clear(); foreach (ResultComponent c in k.Components) parts.Items.Add(c.Name + " [" + c.Unit + "]");
            int usual; parts.SelectedIndex = Usual.TryGetValue(k.Key, out usual) ? usual : 0;
            bool faces = k.Key == "surface_stresses" || k.Key == "surface_strains";
            places.Items.Clear(); if (faces) { places.Items.AddRange(new object[] { "top", "middle", "bottom" }); places.SelectedIndex = 0; }
            Stack.Show(placeField, faces); sortColumn = -1;
            filling = false;
        }

        // ------------------------------------------------------------------ rows

        private void Reload()
        {
            CaseChoice c = cases.SelectedItem as CaseChoice; ResultKind k = Kind;
            if (c == null || k == null) { Say("There are no results. Calculate the model in AxisVM first.", Tone.Warn); return; }
            Cursor = Cursors.WaitCursor;
            try
            {
                int part = Math.Max(0, parts.SelectedIndex); governing = null; ResultTable t;
                if (c.Case != null) t = source.Table(k, c.Case);
                else
                {
                    List<ResultTable> all = source.Cases.Where(c.Of).Select(x => source.Table(k, x)).ToList();
                    t = new ResultTable { Kind = k, Case = new ResultCase { Name = c.Text } };
                    governing = new Dictionary<ResultRow, ResultCase>();
                    foreach (KeyValuePair<ResultRow, ResultCase> kv in ResultMath.Envelope(all, part, c.Largest)) { t.Rows.Add(kv.Key); governing[kv.Key] = kv.Value; }
                    t.Notes = all.SelectMany(x => x.Notes).Distinct().ToList();
                }
                IEnumerable<ResultRow> rows = t.Rows;
                if (places.Items.Count > 0) { string at = (string)places.SelectedItem; rows = rows.Where(r => r.At == at); }
                string find = filter.Text.Trim();
                if (find.Length > 0) rows = rows.Where(r => Matches(r.Element, find));
                if (only.Checked && host.Selected != null)
                {
                    HashSet<ResultElement> on = host.Selected(t.Rows.Select(r => r.Element).Distinct().ToList()); rows = rows.Where(r => on.Contains(r.Element));
                }
                now = new ResultView { Table = t, Rows = rows.ToList(), Component = part };
                Say(string.Join("\n", t.Notes.Take(4)) + (t.Notes.Count > 4 ? "\nand " + (t.Notes.Count - 4) + " more." : ""), Tone.Warn);
                if (sortColumn >= 0) Sort();
                Columns();
                Fill(); Repaint();
            }
            finally { Cursor = Cursors.Default; }
        }

        private void Say(string text, Tone tone) { Stack.Show(notice, text.Length > 0); if (text.Length > 0) notice.Set(text, tone); }

        private static bool Matches(ResultElement e, string find)
        {
            int id;
            if (int.TryParse(find, out id)) return e.Id == id || e.Domain == id;
            foreach (string s in new[] { e.Title, e.Type, e.Section, e.Material, e.Support }) if (s != null && s.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0) return true;
            return e.Rhino.Exists(g => string.Equals(g, find, StringComparison.OrdinalIgnoreCase));
        }

        private void Columns()
        {
            bool surface = Kind.Key.StartsWith("surface"); List<string> h = new List<string> { "Element" };
            if (surface) h.Add("Domain");
            h.AddRange(new[] { "Type", "Material", surface ? "Thickness [m]" : "Section", "At" }); if (governing != null) h.Add("Load case");
            firstValue = h.Count; h.AddRange(Kind.Components.Select(c => c.Name + " [" + c.Unit + "]"));
            if (h.SequenceEqual(heads)) { Mark(); return; }
            heads = h.ToArray(); filling = true;
            grid.RowCount = 0; grid.Columns.Clear();
            for (int i = 0; i < heads.Length; i++)
            {
                DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn { HeaderText = heads[i], SortMode = DataGridViewColumnSortMode.Programmatic, Width = Kit.S(i == 0 ? 120 : i >= firstValue ? 104 : 118) };
                if (i >= firstValue) c.DefaultCellStyle.Alignment = c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
                grid.Columns.Add(c);
            }
            filling = false; Mark();
        }

        private void Mark()
        {
            int part = Math.Max(0, parts.SelectedIndex);
            for (int i = firstValue; i < grid.Columns.Count; i++) grid.Columns[i].DefaultCellStyle.BackColor = i - firstValue == part ? Color.FromArgb(0xF1, 0xF6, 0xFD) : Kit.Paper;
            for (int i = 0; i < grid.Columns.Count; i++) grid.Columns[i].HeaderCell.SortGlyphDirection = i != sortColumn ? SortOrder.None : sortDown ? SortOrder.Descending : SortOrder.Ascending;
        }

        private object Plain(ResultRow r, int column)
        {
            if (column >= firstValue) return r.Values[column - firstValue];
            ResultElement e = r.Element;
            switch (heads[column])
            {
                case "Element": return e.Id;
                case "Domain": return e.Domain;
                case "Type": return e.Type;
                case "Material": return e.Material;
                case "Section": return e.Section;
                case "Thickness [m]": return e.Thickness;
                case "At": return r.At;
                case "Load case": ResultCase c; return governing != null && governing.TryGetValue(r, out c) ? c.Title : "";
            }
            return "";
        }

        private string Cell(ResultRow r, int column)
        {
            if (column == 0) return r.Element.Title;
            object v = Plain(r, column);
            if (v is double) return double.IsNaN((double)v) ? "" : Rounded((double)v).ToString(column >= firstValue ? "0.000" : "0.###", CultureInfo.CurrentCulture);
            return Convert.ToString(v, CultureInfo.CurrentCulture);
        }

        /// <summary>Three decimals, and never "-0".</summary>
        private static double Rounded(double v) { v = Math.Round(v, 3); return v == 0 ? 0 : v; }

        private void Sort()
        {
            if (now == null || sortColumn < 0 || sortColumn >= heads.Length) return;
            int c = sortColumn; List<KeyValuePair<object, ResultRow>> l = now.Rows.Select(r => new KeyValuePair<object, ResultRow>(Plain(r, c), r)).ToList();
            Comparison<object> by = (a, b) =>
            {
                if (a is double && b is double) { bool na = double.IsNaN((double)a), nb = double.IsNaN((double)b); if (na || nb) return na == nb ? 0 : na ? 1 : -1; }
                int o = a is string ? string.Compare((string)a, (string)b, StringComparison.CurrentCultureIgnoreCase) : ((IComparable)a).CompareTo(b);
                return sortDown ? -o : o;
            };
            // OrderBy keeps equal rows in place, so the places along a member stay in order
            now.Rows = l.OrderBy(x => x.Key, Comparer<object>.Create(by)).Select(x => x.Value).ToList();
        }

        private void Fill()
        {
            filling = true;
            grid.RowCount = 0; grid.RowCount = now.Rows.Count; grid.ClearSelection(); Mark(); grid.Invalidate();
            filling = false;
        }

        // ------------------------------------------------------------------ the model

        private void Repaint()
        {
            if (now == null) return;
            now.Component = Math.Max(0, parts.SelectedIndex); Mark(); grid.Invalidate();
            ResultRow hi = null, lo = null; int k = now.Component;
            foreach (ResultRow r in now.Rows)
            {
                double v = r.Values[k]; if (double.IsNaN(v)) continue;
                if (hi == null || v > hi.Values[k]) hi = r; if (lo == null || v < lo.Values[k]) lo = r;
            }
            now.Min = lo == null ? 0 : lo.Values[k]; now.Max = hi == null ? 0 : hi.Values[k];
            highest.Text = Extreme("Largest", hi); lowest.Text = Extreme("Smallest", lo);
            Outcome = now.Rows.Count == 0 ? "Nothing to show for this choice." : Kit.Count(now.Rows.Count, "row", "rows") + ". Axes: " + now.Table.Kind.Axes + ".";
            byPick.Clear();
            view.Show(ResultScene.Build(source.Model, now, byPick), shown != null && (view.Moved || shown == now.Table.Kind)); shown = now.Table.Kind;
            PaintHost();
        }

        private string Extreme(string name, ResultRow r)
        {
            ResultCase c = null; if (r != null && governing != null) governing.TryGetValue(r, out c);
            return r == null ? "" : name + ": " + Rounded(r.Values[now.Component]).ToString("0.###", CultureInfo.CurrentCulture) + " " + now.Value.Unit + "\n" + r.Element.Title + (r.At.Length > 0 ? ", " + r.At : "") + (c == null ? "" : ", " + c.Title);
        }

        private void PaintHost() { if (host.Paint != null) host.Paint(paint.Checked ? now : null); }

        private void Picked(int pick)
        {
            ResultElement e; if (now == null || !byPick.TryGetValue(pick, out e)) return;
            int best = -1;
            for (int i = 0; i < now.Rows.Count; i++)
                if (now.Rows[i].Element == e && (best < 0 || Math.Abs(now.Rows[i].Values[now.Component]) > Math.Abs(now.Rows[best].Values[now.Component]))) best = i;
            if (best < 0) return;
            grid.ClearSelection(); grid.Rows[best].Selected = true;
            if (!grid.Rows[best].Displayed) try { grid.FirstDisplayedScrollingRowIndex = best; } catch (InvalidOperationException) { }
        }

        private List<ResultRow> ChosenRows() { return grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).OrderBy(i => i).Where(i => i < now.Rows.Count).Select(i => now.Rows[i]).ToList(); }
        private List<ResultElement> Chosen() { return now == null ? new List<ResultElement>() : ChosenRows().Select(r => r.Element).Distinct().ToList(); }

        private void RowChosen()
        {
            List<ResultRow> l = now == null ? new List<ResultRow>() : ChosenRows(); if (l.Count == 0) return;
            foreach (KeyValuePair<int, ResultElement> kv in byPick) if (kv.Value == l[0].Element) { view.Selected = kv.Key; break; }
        }

        // ------------------------------------------------------------------ taking it along

        /// <summary>The chosen rows, or all of them when none or one is chosen. Values in full, for a spreadsheet.</summary>
        private string Delimited(string by, CultureInfo culture)
        {
            List<ResultRow> rows = ChosenRows(); if (rows.Count < 2) rows = now.Rows;
            Func<string, string> cell = s => s.IndexOfAny(new[] { '"', '\n', by[0] }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            StringBuilder b = new StringBuilder(string.Join(by, heads.Concat(new[] { "Result", "Case", "Axes", "Rhino object" }).Select(cell)) + "\r\n");
            foreach (ResultRow r in rows)
            {
                List<string> c = new List<string>();
                for (int i = 0; i < heads.Length; i++) { object v = Plain(r, i); c.Add(v is double ? double.IsNaN((double)v) ? "" : ((double)v).ToString("G7", culture) : i == 0 ? r.Element.Title : Convert.ToString(v, culture)); }
                ResultCase g = null; if (governing != null) governing.TryGetValue(r, out g);
                c.Add(now.Table.Kind.Name); c.Add((g ?? now.Table.Case).Title); c.Add(now.Table.Kind.Axes); c.Add(string.Join(" ", r.Element.Rhino));
                b.Append(string.Join(by, c.Select(cell)) + "\r\n");
            }
            return b.ToString();
        }

        private void CopyTable()
        {
            if (now == null || now.Rows.Count == 0) return;
            try { Clipboard.SetText(Delimited("\t", CultureInfo.CurrentCulture)); Outcome = "Copied. Paste it into a spreadsheet."; }
            catch (System.Runtime.InteropServices.ExternalException) { Outcome = "The clipboard is in use by another program. Try again."; }
        }

        private void SaveCsv()
        {
            if (now == null || now.Rows.Count == 0) return;
            using (SaveFileDialog d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = string.Join("_", (now.Table.Kind.Name + " " + now.Table.Case.Title).Split(Path.GetInvalidFileNameChars())) + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                CultureInfo c = CultureInfo.CurrentCulture;
                try { File.WriteAllText(d.FileName, Delimited(c.TextInfo.ListSeparator, c), new UTF8Encoding(true)); Outcome = "Saved " + Path.GetFileName(d.FileName) + "."; }
                catch (Exception ex) { Kit.Say(this, null, Text, "The file could not be saved", ex.Message, Tone.Bad); }
            }
        }
    }

    /// <summary>Results as a 3D picture: force diagrams and deformed members, coloured plates, reaction arrows.</summary>
    internal static class ResultScene
    {
        private static Point3D P(double[] p) { return new Point3D(p[0], p[1], p[2]); }

        public static Scene3 Build(List<ResultElement> model, ResultView v, Dictionary<int, ResultElement> picks)
        {
            Scene3 s = new Scene3 { ScaleTitle = v.Value.Name + " [" + v.Value.Unit + "]", ScaleMin = v.Min, ScaleMax = v.Max };
            ResultKind kind = v.Table.Kind; int k = v.Component;
            HashSet<ResultElement> valued = new HashSet<ResultElement>(v.Rows.Select(r => r.Element));
            bool faces = v.Rows.Count > 0 && v.Rows[0].Element.What == "surface";
            double size = Size(model, v.Rows);
            bool moves = kind.Key == "line_displacements", onLines = v.Rows.Count > 0 && v.Rows[0].Element.What == "line" && kind.Key != "line_reactions" && kind.Key != "edge_hinges";

            foreach (ResultElement e in model)
            {
                if (e.What == "domain") { if (!faces) s.Plates.Add(new Plate3 { Id = -e.Id, Outline = e.Points.Select(P).ToList(), Alpha = 40, Colour = Scene3.Quiet, Context = v.Rows.Count > 0 && !onLines ? false : true }); continue; }
                if (e.Points.Count < 2 || (onLines && !moves && valued.Contains(e))) continue;
                bool member = e.Type == "Beam" || e.Type == "Rib" || e.Type == "Truss" || e.Type == "Spring";
                if (!member && faces) continue;
                Bar3 b = new Bar3 { Id = -1000000 - e.Id, Path = e.Points.Select(P).ToList(), Context = true };
                if (!faces && v.Rows.Count > 0 && v.Rows[0].Element.What == "node") { b.Context = false; b.Width = b.Depth = size * 0.003; b.Tip = Tip(e, null, v); }
                s.Bars.Add(b);
            }

            double most = v.Rows.Count == 0 ? 0 : v.Rows.Max(r => double.IsNaN(r.Values[k]) ? 0 : Math.Abs(r.Values[k]));
            int pick = 0, turn = 0; bool named = false;
            if (faces) foreach (ResultRow r in v.Rows)
            {
                double x = r.Values[k]; if (double.IsNaN(x) || r.Element.Points.Count < 3) continue;
                picks[++pick] = r.Element;
                Point3D[] c = r.Element.Points.Take(4).Select(P).ToArray();
                s.Faces.Add(new Face3 { Id = pick, Corners = c, Values = c.Select(q => x).ToArray(), Tip = Tip(r.Element, r, v) });
            }
            else if (onLines) foreach (IGrouping<ResultElement, ResultRow> g in v.Rows.GroupBy(r => r.Element))
            {
                List<ResultRow> rows = g.Where(r => r.Point != null && !double.IsNaN(r.Values[k])).ToList();
                if (rows.Count == 0) continue;
                picks[++pick] = g.Key; ResultRow top = rows.OrderByDescending(r => Math.Abs(r.Values[k])).First();
                // spring, gap, link: one value for the whole element
                List<Point3D> path = rows.Count > 1 ? rows.Select(r => P(r.Point)).ToList() : g.Key.Points.Select(P).ToList();
                double[] values = rows.Count > 1 ? rows.Select(r => r.Values[k]).ToArray() : path.Select(p => rows[0].Values[k]).ToArray();
                if (moves)
                {
                    double far = Math.Max(1e-9, v.Rows.Max(r => Norm(r.Values))), scale = size * 0.06 / far;
                    for (int i = 0; i < path.Count; i++) { double[] d = rows[Math.Min(i, rows.Count - 1)].Values; path[i] += new Vector3D(Zero(d[0]), Zero(d[1]), Zero(d[2])) * scale; }
                }
                s.Bars.Add(new Bar3 { Id = pick, Path = path, Values = values, Width = size * 0.004, Depth = size * 0.004, Tip = Tip(g.Key, top, v) });
                if (!moves && kind.Key == "line_forces" && most > 1e-9) Diagram(s, pick, path, values, g.Key.LocalZ, size * 0.07 / most, v.Value.Name, Tip(g.Key, top, v));
            }
            else foreach (ResultRow r in v.Rows)
            {
                turn++;
                double x = r.Values[k]; double[] at = r.Point ?? r.Element.Points.FirstOrDefault(); if (double.IsNaN(x) || at == null) continue;
                if (kind.Key == "displacements")
                {
                    // every node in its colour; in a large model every second or tenth, but always the one that moves most
                    bool top = !named && most > 0 && Math.Abs(x) >= most; if (top) named = true;
                    if (top || turn % (1 + v.Rows.Count / 1500) == 0) s.Marks.Add(new Mark3 { At = P(at), Sign = Sign3.Dot, Colour = s.At(x), Label = top ? View3D.Number(x) : null }); continue;
                }
                if (Math.Abs(x) < 5e-4) continue;
                string n = v.Value.Name.ToLowerInvariant(); char axis = n[n.Length - 1]; bool moment = n.Length > 2 || n[0] == 'm' || n[0] == 't';
                Vector3D dir = axis == 'x' ? new Vector3D(1, 0, 0) : axis == 'y' ? new Vector3D(0, 1, 0) : new Vector3D(0, 0, 1);
                s.Arrows.Add(new Arrow3 { At = P(at), Direction = x < 0 ? -dir : dir, Length = Math.Abs(x), Moment = moment, PointsAt = true, OnTop = v.Rows.Count <= 60, Colour = Scene3.Orange, Label = v.Rows.Count <= 60 ? View3D.Number(x) : null });
            }
            if (!faces && !onLines && kind.Key != "displacements") s.ScaleTitle = null;
            return s;
        }

        /// <summary>The force diagram beside the member: moments on the side that is in tension, forces on the side of the local axis.</summary>
        private static void Diagram(Scene3 s, int id, List<Point3D> path, double[] values, double[] localZ, double scale, string component, string tip)
        {
            Vector3D x = path[path.Count - 1] - path[0]; if (x.Length < 1e-9) return; x.Normalize();
            Vector3D up = Math.Abs(x.Z) > 0.999 ? new Vector3D(1, 0, 0) : new Vector3D(0, 0, 1) - x * x.Z; up.Normalize();
            if (localZ != null) up = new Vector3D(localZ[0], localZ[1], localZ[2]);
            Vector3D y = Vector3D.CrossProduct(up, x), aside = component == "Mz" ? -y : component == "Vy" ? y : up;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                Vector3D a = aside * (values[i] * scale), b = aside * (values[i + 1] * scale);
                s.Faces.Add(new Face3 { Id = id, Corners = new[] { path[i], path[i + 1], path[i + 1] + b, path[i] + a }, Values = new[] { values[i], values[i + 1], values[i + 1], values[i] }, Tip = tip });
            }
        }

        private static string Tip(ResultElement e, ResultRow r, ResultView v)
        {
            StringBuilder b = new StringBuilder(e.Title);
            if (e.What == "surface" && e.Domain > 0) b.Append(", domain " + e.Domain);
            string about = string.Join(", ", new[] { e.Type, e.Section, e.Material, e.Thickness > 0 ? e.Thickness.ToString("0.###") + " m" : "" }.Where(x => !string.IsNullOrEmpty(x)));
            if (about.Length > 0) b.Append("\n" + about);
            if (r != null) b.Append("\n" + v.Value.Name + " = " + r.Values[v.Component].ToString("0.###") + " " + v.Value.Unit + (r.At.Length > 0 ? " at " + r.At : ""));
            return b.ToString();
        }

        private static double Zero(double v) { return double.IsNaN(v) ? 0 : v; }
        private static double Norm(double[] d) { return Math.Sqrt(Zero(d[0]) * Zero(d[0]) + Zero(d[1]) * Zero(d[1]) + Zero(d[2]) * Zero(d[2])); }

        private static double Size(List<ResultElement> model, List<ResultRow> rows)
        {
            Rect3D box = Rect3D.Empty;
            foreach (ResultElement e in model) foreach (double[] p in e.Points) box.Union(P(p));
            if (box.IsEmpty) foreach (ResultRow r in rows) foreach (double[] p in r.Element.Points) box.Union(P(p));
            return box.IsEmpty ? 1 : Math.Max(0.1, Math.Sqrt(box.SizeX * box.SizeX + box.SizeY * box.SizeY + box.SizeZ * box.SizeZ));
        }
    }
}
