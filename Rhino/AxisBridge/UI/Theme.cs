using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Nextra.Ui;

namespace AxisBridge.UI
{
    /// <summary>Shared look of the AxisBridge dialogs: fonts, colours and small layout helpers.</summary>
    public static class Theme
    {
        public const string VariesItem = "‹varies - keep each object's value›";
        public const string VariesCue = "‹varies› blank = keep each object's value,  - = clear on all";

        public static readonly Font Body = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Bold = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Title = new Font("Segoe UI Semibold", 11F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Small = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);

        public static readonly Color HintColor = Kit.Faint;
        public static readonly Color Accent = Kit.Action;
        public static readonly Color Background = Kit.Paper;
        public static readonly Color WarnBack = Color.FromArgb(255, 246, 214);

        /// <summary>Applies the standard dialog settings.</summary>
        public static void Dialog(Form f, string title, Size size)
        {
            f.Text = title;
            f.Font = Body;
            f.BackColor = Background;
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.StartPosition = FormStartPosition.CenterParent;
            f.FormBorderStyle = FormBorderStyle.Sizable;
            f.MinimizeBox = false;
            f.MaximizeBox = true;
            f.ShowInTaskbar = false;
            f.ClientSize = new Size(Kit.S(size.Width), Kit.S(size.Height));
            f.Load += (s, e) => StyleAll(f);   // before it is visible, so nothing changes its look before your eyes
            f.MinimumSize = new Size(Kit.S(Math.Min(size.Width, 640)), Kit.S(Math.Min(size.Height, 420)));
        }

        /// <summary>Grey, wrapping help text.</summary>
        public static Label Hint(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(Kit.S(560), 0),
                ForeColor = HintColor,
                Font = Small,
                Margin = new Padding(3, 0, 3, 6)
            };
        }

        /// <summary>The white strip at the top of a dialog: a small drawing, the title and one line about it.</summary>
        /// <param name="mark">what the dialog is about: point, line, surface, library, link, copy or show</param>
        public static Panel Header(string mark, string title, string subtitle)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = Kit.S(60), BackColor = Kit.Paper, AccessibleName = title, AccessibleDescription = subtitle };
            Image icon = Mark(mark);
            p.Disposed += (o, e) => icon.Dispose();
            p.Resize += (o, e) => p.Invalidate();
            p.Paint += (o, e) =>
            {
                int x = Kit.S(60), w = p.Width - x - Kit.S(12);
                e.Graphics.DrawImage(icon, Kit.S(18), (p.Height - icon.Height) / 2);
                TextRenderer.DrawText(e.Graphics, title, Kit.Text(17f, true), new Rectangle(x, Kit.S(10), w, Kit.S(24)), Kit.Ink, OneLine);
                TextRenderer.DrawText(e.Graphics, subtitle, Kit.Body, new Rectangle(x, Kit.S(33), w, Kit.S(20)), Kit.Ink2, OneLine);
                using (var line = new Pen(Kit.Line)) e.Graphics.DrawLine(line, 0, p.Height - 1, p.Width, p.Height - 1);
            };
            return p;
        }
        private const TextFormatFlags OneLine = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        /// <summary>The small drawing of a dialog, 30 px square.</summary>
        public static Image Mark(string mark)
        {
            var image = new Bitmap(Kit.S(30), Kit.S(30));
            using (Graphics g = Graphics.FromImage(image))
            using (var pen = new Pen(Kit.Action, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var soft = new SolidBrush(Kit.Soft))
            using (var full = new SolidBrush(Kit.Action))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(image.Width / 30f, image.Height / 30f);
                PointF[] slab = { new PointF(2, 20), new PointF(18, 20), new PointF(28, 9), new PointF(12, 9) };
                switch (mark)
                {
                    case "point":
                        g.FillPolygon(soft, new[] { new PointF(15, 13), new PointF(6, 26), new PointF(24, 26) });
                        g.DrawPolygon(pen, new[] { new PointF(15, 13), new PointF(6, 26), new PointF(24, 26) });
                        g.FillEllipse(full, 10, 4, 10, 10);
                        break;
                    case "line":
                        g.DrawLine(pen, 5, 24, 25, 6); g.FillEllipse(full, 1, 20, 8, 8); g.FillEllipse(full, 21, 2, 8, 8);
                        break;
                    case "surface":
                        g.FillPolygon(soft, slab); g.DrawPolygon(pen, slab); g.DrawLine(pen, 2, 25, 18, 25); g.DrawLine(pen, 18, 25, 28, 14);
                        break;
                    case "library":
                        g.FillRectangle(soft, 4, 4, 22, 22); g.DrawRectangle(pen, 4, 4, 22, 22); g.DrawLine(pen, 4, 11, 26, 11); g.DrawLine(pen, 4, 18, 26, 18); g.DrawLine(pen, 12, 4, 12, 26);
                        break;
                    case "copy":
                        g.DrawRectangle(pen, 3, 3, 16, 16); g.FillRectangle(soft, 11, 11, 16, 16); g.DrawRectangle(pen, 11, 11, 16, 16);
                        break;
                    case "show":
                        g.DrawBezier(pen, 2, 15, 8, 4, 22, 4, 28, 15); g.DrawBezier(pen, 2, 15, 8, 26, 22, 26, 28, 15); g.FillEllipse(full, 10, 10, 10, 10);
                        break;
                    default: // link: one arrow each way
                        g.DrawLine(pen, 3, 10, 26, 10); g.DrawLines(pen, new[] { new PointF(20, 4), new PointF(26, 10), new PointF(20, 16) });
                        g.DrawLine(pen, 4, 21, 27, 21); g.DrawLines(pen, new[] { new PointF(10, 15), new PointF(4, 21), new PointF(10, 27) });
                        break;
                }
            }
            return image;
        }

        /// <summary>Says something in a window of the toolbox instead of a message box.</summary>
        public static void Say(IWin32Window owner, string mark, string title, string headline, string text, bool warn)
        {
            using (Image icon = Mark(mark)) Kit.Say(owner, icon, title, headline, text, warn ? Tone.Warn : Tone.Info);
        }

        /// <summary>Rounded button: filled blue when primary, white with a thin border otherwise.</summary>
        public static void StyleButton(Button b, bool primary)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            bool hover = false;
            b.MouseEnter += (s, e) => { hover = true; b.Invalidate(); };
            b.MouseLeave += (s, e) => { hover = false; b.Invalidate(); };
            b.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.Clear(b.Parent != null && b.Parent.BackColor.A == 255 ? b.Parent.BackColor : Kit.Paper);
                Color fill = primary ? !b.Enabled ? Kit.Line : hover ? Kit.ActionDark : Kit.Action : hover && b.Enabled ? Kit.Soft : Kit.Paper;
                Kit.Box(g, b.ClientRectangle, Kit.S(6), fill, primary ? fill : b.Enabled ? Kit.Edge : Kit.Line, 1f);
                TextRenderer.DrawText(g, b.Text, b.Font, b.ClientRectangle, primary ? Color.White : b.Enabled ? Kit.Ink : Kit.Edge,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (b.Focused && b.TopLevelControl is Form)
                    using (GraphicsPath ring = Kit.Round(new RectangleF(Kit.S(3), Kit.S(3), b.Width - Kit.S(6) - 1, b.Height - Kit.S(6) - 1), Kit.S(4)))
                    using (var pen = new Pen(primary ? Color.White : Kit.Action) { DashStyle = DashStyle.Dot }) { g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawPath(pen, ring); }
            };
        }

        /// <summary>Applies the flat button and grid look to every control that has not been styled yet.</summary>
        public static void StyleAll(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var b = c as Button;
                if (b != null && b.FlatStyle != FlatStyle.Flat) StyleButton(b, false);
                var box = c as ComboBox;
                if (box != null && box.DropDownStyle == ComboBoxStyle.DropDown)
                {
                    // Windows marks the whole text of such a box whenever it is resized
                    EventHandler unmark = (s, e) => { if (!box.Focused && box.IsHandleCreated) box.SelectionLength = 0; };
                    box.SizeChanged += unmark; box.HandleCreated += unmark;
                    Form around = box.FindForm(); if (around != null) around.Shown += unmark;
                }
                var g = c as DataGridView;
                if (g != null) StyleGrid(g);
                StyleAll(c);
            }
        }

        /// <summary>The table look of the toolbox; the headers may wrap here, and the row handles stay where a table has them.</summary>
        public static void StyleGrid(DataGridView g)
        {
            bool handles = g.RowHeadersVisible;
            KitGrid.Style(g);
            g.RowHeadersVisible = handles;
            g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.RowHeadersDefaultCellStyle.BackColor = Kit.Paper;
            g.RowHeadersDefaultCellStyle.SelectionBackColor = Kit.Soft;
            g.CellBorderStyle = DataGridViewCellBorderStyle.Single;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        }

        /// <summary>Bottom bar with Apply / Cancel on the right and a hint on the left.</summary>
        public static Panel Buttons(Form f, string okText, out Button ok, out Button cancel, string leftHint = null)
        {
            var p = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(12, 10, 12, 10), BackColor = Color.White };
            var okB = new Button { Text = okText, Width = 110, Height = 30, Font = Bold, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            var cancelB = new Button { Text = "Cancel", Width = 100, Height = 30, DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            StyleButton(okB, true);
            StyleButton(cancelB, false);
            ok = okB;
            cancel = cancelB;
            p.Controls.Add(okB);
            p.Controls.Add(cancelB);
            p.Layout += (s, e) =>
            {
                cancelB.Location = new Point(p.ClientSize.Width - p.Padding.Right - cancelB.Width, p.Padding.Top);
                okB.Location = new Point(cancelB.Left - 8 - okB.Width, p.Padding.Top);
            };
            if (!string.IsNullOrEmpty(leftHint))
            {
                var h = Hint(leftHint);
                h.Location = new Point(12, 16);
                h.MaximumSize = new Size(420, 0);
                p.Controls.Add(h);
            }
            f.AcceptButton = ok;
            f.CancelButton = cancel;
            return p;
        }

        /// <summary>Thin separator strip above the button bar.</summary>
        public static Control Separator()
        {
            return new Label { Dock = DockStyle.Bottom, Height = 1, BackColor = Kit.Line };
        }
    }

    /// <summary>
    /// A scrollable two-column "label | editor" page. Rows remember their controls so a whole row
    /// can be shown or hidden when the element type changes.
    /// </summary>
    public class FieldPage : Panel
    {
        private readonly TableLayoutPanel table;
        private int row;

        public FieldPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            Padding = new Padding(Kit.S(14), Kit.S(12), Kit.S(18), Kit.S(10));
            BackColor = Kit.Paper;

            table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Kit.S(150)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(table);
        }

        /// <summary>A bold section title spanning the page.</summary>
        public Row Section(string title)
        {
            var l = new Label { Text = title, Font = Kit.Text(14f, true), ForeColor = Kit.Ink, AutoSize = true, Margin = new Padding(0, row == 0 ? 0 : 12, 0, 4) };
            table.Controls.Add(l, 0, row);
            table.SetColumnSpan(l, 3);
            row++;
            return new Row(l);
        }

        /// <summary>Label + editor (+ optional button) + optional hint underneath.</summary>
        public Row Add(string label, Control editor, string hint = null, Control button = null)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(3, 7, 3, 3) };
            editor.Margin = new Padding(3, 3, 3, hint == null ? 6 : 1);
            if (editor.Dock == DockStyle.None) editor.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(editor, 1, row);
            if (button != null)
            {
                button.Margin = new Padding(3, 2, 0, 2);
                table.Controls.Add(button, 2, row);
            }
            row++;

            var r = new Row(lbl, editor, button);
            if (hint != null)
            {
                Label h = Theme.Hint(hint);
                table.Controls.Add(h, 1, row);
                r.Add(h);
                row++;
            }
            return r;
        }

        /// <summary>A full-width control (e.g. a note or a grid).</summary>
        public Row AddWide(Control c)
        {
            table.Controls.Add(c, 0, row);
            table.SetColumnSpan(c, 3);
            row++;
            return new Row(c);
        }

        /// <summary>The controls of one visual row, shown and hidden together.</summary>
        public class Row
        {
            private readonly List<Control> controls = new List<Control>();
            public Row(params Control[] cs) { foreach (Control c in cs) if (c != null) controls.Add(c); }
            public void Add(Control c) { controls.Add(c); }
            public bool Visible
            {
                set { foreach (Control c in controls) c.Visible = value; }
            }
        }
    }
}
