// Where every control of a window stands, for the films: make.py puts a frame round a control that it finds by its text.
// Used by both halves (Films in AxisVM, RhinoFilms in Rhino). C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal static class ControlMap
{
    private static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ").Replace("\t", " ") + "\""; }
    public static string Entry(string text, Rectangle r, string kind, int parent) { return "[" + Q(text) + "," + r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + Q(kind) + "," + parent + "]"; }

    /// <summary>[[text, x, y, width, height, kind, parent], ...] in pixels of the window; kind is Label for plain text.</summary>
    public static string Of(Form f)
    {
        List<string> all = new List<string>(); int next = 0; Walk(f, f, new Rectangle(0, 0, f.Width, f.Height), all, ref next); return "[" + string.Join(",", all) + "]";
    }
    private static void Walk(Form f, Control c, Rectangle clip, List<string> all, ref int next)
    {
        int me = next++;
        foreach (Control k in c.Controls)
        {
            if (!k.Visible) continue; Rectangle r = k.RectangleToScreen(new Rectangle(Point.Empty, k.Size));
            r.Offset(-f.Left, -f.Top); Rectangle seen = Rectangle.Intersect(r, clip); if (seen.Width < 4 || seen.Height < 4) continue;
            string kind = k is Label ? "Label" : k is Button ? "Button" : k is CheckBox ? "Check" : k is RadioButton ? "Radio" : k is ComboBox ? "Combo" : k is TextBoxBase ? "Text" : k is DataGridView ? "Grid" : k is GroupBox ? "Group" : k is TabControl ? "Tabs" : "Other";
            if (kind != "Other" || k.Controls.Count == 0) all.Add(Entry(k is TextBoxBase || k is ComboBox || k is DataGridView || k is TabControl ? k.Name : k.Text, seen, kind, me));
            TabControl t = k as TabControl; if (t != null) for (int i = 0; i < t.TabPages.Count; i++) { Rectangle h = t.GetTabRect(i); h.Offset(r.X, r.Y); all.Add(Entry("tab " + t.TabPages[i].Text, h, "Tab", me)); }
            DataGridView g = k as DataGridView; if (g != null) foreach (DataGridViewColumn q in g.Columns.Cast<DataGridViewColumn>().Where(q => q.Displayed)) { Rectangle h = g.GetColumnDisplayRectangle(q.Index, true); h.Height = Math.Min(h.Height, g.ColumnHeadersHeight + Math.Min(3, Math.Max(1, g.RowCount)) * g.RowTemplate.Height); h.Offset(r.X, r.Y); all.Add(Entry("column " + q.HeaderText, h, "Column", me)); }
            Walk(f, k, seen, all, ref next);
        }
    }
}
