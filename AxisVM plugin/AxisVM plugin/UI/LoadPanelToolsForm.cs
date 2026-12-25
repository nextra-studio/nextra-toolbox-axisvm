using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    public enum LoadPanelOperation { PanelToDomain, DomainToPanel, SplitPanelByLines, MergePanels }

    /// <summary>
    /// The choices of Load panel tools. What the user selected decides which tiles can be used; the first one that fits
    /// is already chosen.
    /// </summary>
    internal class LoadPanelToolsForm : KitForm
    {
        public LoadPanelOperation Operation { get; private set; }
        /// <summary>Whether the converted source object is removed once its counterpart exists.</summary>
        public bool DeleteOriginal { get; private set; }

        private static bool lastDelete;
        private readonly Tile radPanelToDomain, radDomainToPanel, radSplit, radMerge;
        private readonly Tick chkDeleteOriginal;
        private readonly Notice note;
        private readonly KitButton btnOk;
        private readonly string domainDefaults;
        private readonly int panels, domains, lines;

        /// <param name="domainDefaults">thickness and material a new domain gets, for example "200 mm, C25/30"</param>
        public LoadPanelToolsForm(string domainDefaults, int panels, int domains, int lines, Scene3 scene)
            : base(ModelScene.Icon("LoadPanelTools"), "Load panel tools", "Convert, split or merge load panels.", 440, 500)
        {
            this.domainDefaults = domainDefaults; this.panels = panels; this.domains = domains; this.lines = lines;
            string chip = panels > 0 ? Kit.Count(panels, "panel", "panels") : "";
            if (domains > 0) chip += (chip.Length > 0 ? " · " : "") + Kit.Count(domains, "domain", "domains");
            if (lines > 0) chip += (chip.Length > 0 ? " · " : "") + Kit.Count(lines, "line", "lines");
            Chip = chip;

            Card what = Step("What do you want to do?", null);
            radPanelToDomain = new Tile("Panel to domain", panels > 0 ? "Load panel becomes a slab" : "Select load panels first", delegate(Graphics g, RectangleF r) { Convert(g, r, Kit.Blue, Kit.Green); });
            radDomainToPanel = new Tile("Domain to panel", domains > 0 ? "Slab becomes a load panel" : "Select domains first", delegate(Graphics g, RectangleF r) { Convert(g, r, Kit.Green, Kit.Blue); });
            radSplit = new Tile("Split", panels > 0 && lines > 0 ? "Cut panels along lines" : "Select panels and cutting lines", delegate(Graphics g, RectangleF r) { Parts(g, r, true); });
            radMerge = new Tile("Merge", panels > 1 ? "Join neighbouring panels" : "Select two or more panels", delegate(Graphics g, RectangleF r) { Parts(g, r, false); });
            radPanelToDomain.Enabled = panels > 0; radDomainToPanel.Enabled = domains > 0; radSplit.Enabled = panels > 0 && lines > 0; radMerge.Enabled = panels > 1;
            what.Put(new Columns(2, radPanelToDomain, radDomainToPanel, radSplit, radMerge));

            Card how = Step(null, null);
            note = how.Put(new Notice("", Tone.Info));
            chkDeleteOriginal = how.Put(new Tick("Delete the original", ""));
            chkDeleteOriginal.Checked = lastDelete;

            Card picture = Side.Put(new Card("Your selection", null));
            picture.Padding = new Padding(Kit.S(8), Kit.S(12), Kit.S(8), Kit.S(8));
            View3D view = picture.Put(new View3D(380));

            btnOk = Ok; Ok.Click += BtnOk_Click;
            (radSplit.Enabled ? radSplit : radDomainToPanel.Enabled && !radPanelToDomain.Enabled ? radDomainToPanel : radPanelToDomain).Checked = true;
            foreach (Tile t in new[] { radPanelToDomain, radDomainToPanel, radSplit, radMerge }) t.CheckedChanged += delegate(object s, EventArgs e) { if (((Tile)s).Checked) Changed(); };
            chkDeleteOriginal.CheckedChanged += delegate { Changed(); };
            view.Show(scene ?? new Scene3(), false);
            Changed();
        }

        private void Changed()
        {
            bool keep = !chkDeleteOriginal.Checked;
            Stack.Show(chkDeleteOriginal, radPanelToDomain.Checked || radDomainToPanel.Checked);
            if (radPanelToDomain.Checked)
            {
                note.Set("New domains get " + domainDefaults + ". Change that in AxisVM afterwards.", Tone.Info);
                chkDeleteOriginal.Text = "Delete the load panel afterwards"; chkDeleteOriginal.Hint = "Its area loads move to the new domain.";
                Ok.Text = "Create " + Kit.Count(panels, "domain", "domains");
                Outcome = keep ? "The load panels stay." : "The load panels are replaced; their loads move along.";
            }
            else if (radDomainToPanel.Checked)
            {
                note.Set("The new panel follows the outline of the domain.", Tone.Info);
                chkDeleteOriginal.Text = "Delete the domain afterwards"; chkDeleteOriginal.Hint = "Loads on the domain are deleted with it. The result says how many.";
                Ok.Text = "Create " + Kit.Count(domains, "panel", "panels");
                Outcome = keep ? "The domains stay." : "The domains and the loads on them are deleted.";
            }
            else if (radSplit.Checked)
            {
                note.Set("Each line must run from edge to edge of the panel. The parts keep the loads and the edges that carry them. A cutting beam or rib carries load too.", Tone.Info);
                Ok.Text = "Split " + Kit.Count(panels, "panel", "panels");
                Outcome = "The panels are replaced by their parts.";
            }
            else
            {
                note.Set("The panels must lie in one plane, touch along whole edges and have the same loads. Groups that do not touch are merged separately.", Tone.Info);
                Ok.Text = "Merge " + Kit.Count(panels, "panel", "panels");
                Outcome = "Lines between the panels stay, but no longer receive load.";
            }
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            Operation = radPanelToDomain.Checked ? LoadPanelOperation.PanelToDomain : radDomainToPanel.Checked ? LoadPanelOperation.DomainToPanel
                : radMerge.Checked ? LoadPanelOperation.MergePanels : LoadPanelOperation.SplitPanelByLines;
            lastDelete = chkDeleteOriginal.Checked;
            // Splitting and merging replace the panels by definition.
            DeleteOriginal = Operation == LoadPanelOperation.SplitPanelByLines || Operation == LoadPanelOperation.MergePanels || chkDeleteOriginal.Checked;
            DialogResult = DialogResult.OK;
        }

        private static void Slab(Graphics g, float x, float y, float w, float h, Color c)
        {
            PointF[] p = { new PointF(x + 10, y), new PointF(x + w + 10, y), new PointF(x + w, y + h), new PointF(x, y + h) };
            using (Brush b = new SolidBrush(Color.FromArgb(50, c))) g.FillPolygon(b, p);
            using (Pen q = new Pen(c, 2) { LineJoin = LineJoin.Round }) g.DrawPolygon(q, p);
        }
        private static void To(Graphics g, float x1, float x2, float y)
        {
            using (Pen p = new Pen(Kit.Ink2, 2)) using (AdjustableArrowCap cap = new AdjustableArrowCap(3.5f, 3.5f)) { p.CustomEndCap = cap; g.DrawLine(p, x1, y, x2, y); }
        }
        private static void Convert(Graphics g, RectangleF r, Color a, Color b)
        {
            float w = 48, h = 28, x = (r.Width - 2 * w - 46) / 2, y = (r.Height - h) / 2;
            Slab(g, x, y, w, h, a); To(g, x + w + 14, x + w + 32, y + h / 2); Slab(g, x + w + 36, y, w, h, b);
        }
        private static void Parts(Graphics g, RectangleF r, bool split)
        {
            float w = 50, h = 28, x = (r.Width - 2 * w - 52) / 2, y = (r.Height - h) / 2;
            for (int i = 0; i < 2; i++)
            {
                float at = x + i * (w + 40); bool two = split == (i == 1);
                if (two) { Slab(g, at, y, w / 2 - 3, h, Kit.Blue); Slab(g, at + w / 2 + 4, y, w / 2 - 3, h, Kit.Blue); }
                else
                {
                    Slab(g, at, y, w, h, Kit.Blue);
                    if (split) using (Pen p = new Pen(Kit.Orange, 2.4f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, at + w / 2 + 13, y - 5, at + w / 2 - 3, y + h + 5);
                }
            }
            To(g, x + w + 14, x + w + 32, y + h / 2);
        }
    }
}
