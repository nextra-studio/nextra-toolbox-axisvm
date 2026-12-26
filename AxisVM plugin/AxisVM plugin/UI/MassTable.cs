using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>Which loads vibrate with the floor, and how much of each: tick and type the percent. Dead load starts ticked with 100 %, a live load of a floor with 10 %.</summary>
    internal sealed class MassTable : DataGridView
    {
        private List<SlsLoadCase> cases = new List<SlsLoadCase>(); private bool filling;
        public event EventHandler Changed;

        public MassTable()
        {
            KitGrid.Style(this); AllowUserToAddRows = false; AllowUserToResizeRows = false; AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; Width = Kit.S(360);
            Columns.Add(new DataGridViewCheckBoxColumn { Name = "On", HeaderText = "", FillWeight = 16 }); Columns.Add(new DataGridViewTextBoxColumn { Name = "Case", HeaderText = "Load case", ReadOnly = true, FillWeight = 62 }); Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "Kind", ReadOnly = true, FillWeight = 62 }); Columns.Add(new DataGridViewTextBoxColumn { Name = "Share", HeaderText = "%", FillWeight = 28 });
            foreach (DataGridViewColumn c in Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
            CurrentCellDirtyStateChanged += delegate { if (IsCurrentCellDirty && CurrentCell is DataGridViewCheckBoxCell) CommitEdit(DataGridViewDataErrorContexts.Commit); }; CellValueChanged += Edited;
        }

        public void Fill(List<SlsLoadCase> all)
        {
            cases = all; filling = true; Rows.Clear(); foreach (SlsLoadCase c in all) Rows.Add(c.Mass != 0, c.Name, MassShare.Kind(c), Text(c.Mass)); filling = false; Height = ColumnHeadersHeight + Kit.S(4) + Rows.Cast<DataGridViewRow>().Take(8).Sum(r => r.Height); ClearSelection();
        }
        public List<SlsLoadCase> Cases { get { return cases; } }
        internal void Tick(int row, bool on) { Rows[row].Cells["On"].Value = on; }
        internal void Share(int row, string percent) { Rows[row].Cells["Share"].Value = percent; }

        private void Edited(object sender, DataGridViewCellEventArgs e)
        {
            if (filling || e.RowIndex < 0 || e.RowIndex >= cases.Count) return; SlsLoadCase c = cases[e.RowIndex]; DataGridViewRow r = Rows[e.RowIndex]; double x;
            if (Columns[e.ColumnIndex].Name == "On") c.Mass = Convert.ToBoolean(r.Cells["On"].Value ?? false) ? MassShare.Ticked(c) : 0;
            else if (string.IsNullOrWhiteSpace(Convert.ToString(r.Cells["Share"].Value))) c.Mass = 0; else if (double.TryParse(Convert.ToString(r.Cells["Share"].Value).Replace("%", "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out x)) c.Mass = Math.Max(0, Math.Min(100, x));
            filling = true; r.Cells["On"].Value = c.Mass != 0; r.Cells["Share"].Value = Text(c.Mass); filling = false; if (Changed != null) Changed(this, EventArgs.Empty);
        }
        private static string Text(double x) { return x == 0 ? "" : x.ToString("0.##", CultureInfo.InvariantCulture); }
    }
}
