using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>A column of a LiveTable: what it shows, and how a typed value goes back.</summary>
    internal sealed class LiveColumn<T>
    {
        public string Name = "", Header = "", Hint = ""; public float Weight = 60; public Func<T, string> Text; public Action<T, string> Put; public string[] Choices;
        /// <summary>Colour behind the text; null: none.</summary>
        public Func<T, Color?> Back;
        /// <summary>False: the value was found or is a default, and is drawn grey.</summary>
        public Func<T, bool> Own; public bool Strong;
    }

    /// <summary>
    /// A table that asks for its text only for the rows on the screen, so it opens at once with thousands of rows.
    /// Click a header to sort. The rows are objects; the selection is kept by object.
    /// </summary>
    internal sealed class LiveTable<T> : DataGridView where T : class
    {
        private readonly List<LiveColumn<T>> cols = new List<LiveColumn<T>>(); private List<T> all = new List<T>(), shown = new List<T>(); private Func<T, bool> filter; private int sort = -1; private bool down, quiet, pending; private Font grey, strong;
        /// <summary>The user chose other rows.</summary>
        public event Action Chose;
        /// <summary>Values were typed; comes once after all cells of one action.</summary>
        public event Action Edited;

        public LiveTable(params LiveColumn<T>[] columns)
        {
            KitGrid.Style(this); Dock = DockStyle.Fill; VirtualMode = true; AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = false; SelectionMode = DataGridViewSelectionMode.FullRowSelect; AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True; ColumnHeadersHeight = Kit.S(60); grey = new Font(Font, FontStyle.Italic); strong = new Font(Font, FontStyle.Bold);
            foreach (LiveColumn<T> c in columns)
            {
                cols.Add(c); DataGridViewColumn d; if (c.Choices != null) { DataGridViewComboBoxColumn b = new DataGridViewComboBoxColumn { FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing }; b.Items.AddRange(c.Choices); d = b; } else d = new DataGridViewTextBoxColumn();
                d.Name = c.Name; d.HeaderText = c.Header; d.ToolTipText = c.Hint; d.FillWeight = c.Weight; d.MinimumWidth = Kit.S(34); d.ReadOnly = c.Put == null; d.SortMode = DataGridViewColumnSortMode.Programmatic; Columns.Add(d);
            }
            if (columns.Any(c => c.Put != null)) GridTools.Attach(this); MultiSelect = true;
            CellValueNeeded += (s, e) => { if (e.RowIndex >= 0 && e.RowIndex < shown.Count) e.Value = cols[e.ColumnIndex].Text(shown[e.RowIndex]) ?? ""; };
            CellValuePushed += (s, e) => { if (e.RowIndex < 0 || e.RowIndex >= shown.Count || cols[e.ColumnIndex].Put == null) return; cols[e.ColumnIndex].Put(shown[e.RowIndex], Convert.ToString(e.Value, CultureInfo.InvariantCulture).Trim()); Later(); };
            CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= shown.Count) return; LiveColumn<T> c = cols[e.ColumnIndex]; T t = shown[e.RowIndex];
                if (c.Back != null) { Color? b = c.Back(t); if (b != null) { e.CellStyle.BackColor = b.Value; e.CellStyle.SelectionBackColor = Color.FromArgb((b.Value.R + 0xCF) / 2, (b.Value.G + 0xDF) / 2, (b.Value.B + 0xF8) / 2); } }
                if (c.Own != null && !c.Own(t)) { e.CellStyle.Font = grey; e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Kit.Faint; } else if (c.Strong || c.Own != null) e.CellStyle.Font = strong;
            };
            DataError += (s, e) => { e.ThrowException = false; };
            CurrentCellDirtyStateChanged += (s, e) => { if (IsCurrentCellDirty && CurrentCell is DataGridViewComboBoxCell) CommitEdit(DataGridViewDataErrorContexts.Commit); };
            ColumnHeaderMouseClick += (s, e) => { if (e.Button != MouseButtons.Left) return; down = sort == e.ColumnIndex && !down; sort = e.ColumnIndex; List<T> keep = Chosen; Order(); Fill(keep, false); };
            SelectionChanged += (s, e) => { if (!quiet && Chose != null) Chose(); };
        }
        protected override void Dispose(bool disposing) { if (disposing) { grey.Dispose(); strong.Dispose(); } base.Dispose(disposing); }

        /// <summary>One call of Edited after a paste into a hundred cells, when the table has finished with them.</summary>
        private void Later()
        {
            if (pending) return; pending = true; Action go = () => { pending = false; if (Edited != null) Edited(); Invalidate(); }; if (IsHandleCreated) BeginInvoke(go); else go();
        }
        /// <summary>The rows; what was selected stays selected where it is still there.</summary>
        public void Set(IEnumerable<T> rows) { List<T> keep = Chosen; all = rows.ToList(); Order(); Fill(keep, false); }
        /// <summary>Only the rows that pass; null: all.</summary>
        public void Only(Func<T, bool> pass) { List<T> keep = Chosen; filter = pass; Order(); Fill(keep, false); }
        public IList<T> Shown { get { return shown; } }
        private void Order()
        {
            shown = filter == null ? all.ToList() : all.Where(filter).ToList(); foreach (DataGridViewColumn c in Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None; if (sort < 0) return;
            Columns[sort].HeaderCell.SortGlyphDirection = down ? SortOrder.Descending : SortOrder.Ascending; double d; var keyed = shown.Select(t => { string x = cols[sort].Text(t) ?? ""; bool n = double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out d); return new { T = t, Empty = x.Length == 0, IsText = !n, Number = n ? d : 0, Text = x }; }).ToList();
            shown = (down ? keyed.OrderBy(k => k.Empty).ThenBy(k => k.IsText).ThenByDescending(k => k.Number).ThenByDescending(k => k.Text, StringComparer.OrdinalIgnoreCase) : keyed.OrderBy(k => k.Empty).ThenBy(k => k.IsText).ThenBy(k => k.Number).ThenBy(k => k.Text, StringComparer.OrdinalIgnoreCase)).Select(k => k.T).ToList();
        }
        private void Fill(List<T> keep, bool reveal)
        {
            quiet = true; try { if (IsCurrentCellInEditMode) CancelEdit(); int first = FirstDisplayedScrollingRowIndex; if (RowCount != shown.Count) RowCount = shown.Count; Pick(keep, reveal); if (!reveal && first > 0 && first < shown.Count) try { FirstDisplayedScrollingRowIndex = first; } catch (InvalidOperationException) { } } finally { quiet = false; } Invalidate();
        }
        private void Pick(List<T> keep, bool reveal)
        {
            HashSet<T> want = new HashSet<T>(keep); int one = -1; ClearSelection(); if (want.Count > 0) for (int i = 0; i < shown.Count; i++) if (want.Contains(shown[i])) { if (one < 0) { one = i; if (Columns.Count > 0) try { CurrentCell = this[Columns.Cast<DataGridViewColumn>().First(c => c.Visible).Index, i]; } catch (InvalidOperationException) { } } Rows[i].Selected = true; }
            if (reveal && one >= 0) KitGrid.Reveal(Rows[one]);
        }
        public List<T> Chosen { get { return SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < shown.Count).OrderBy(i => i).Select(i => shown[i]).ToList(); } }
        /// <summary>Selects rows and scrolls to the first one, without calling Chose.</summary>
        public void Choose(IEnumerable<T> rows) { quiet = true; try { Pick(rows.ToList(), true); } finally { quiet = false; } }
        public void ShowColumn(string name, bool on) { if (Columns[name].Visible != on) Columns[name].Visible = on; }
    }
}
