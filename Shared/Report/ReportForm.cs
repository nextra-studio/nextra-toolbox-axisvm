// Asks what the report has to hold and where it goes, then makes it. The same for every tool. C# 5.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Nextra.Ui;

namespace Nextra.Report
{
    internal sealed class ReportForm : KitForm
    {
        private readonly Picker what = new Picker(), kind = new Picker(); private readonly Func<bool, ReportPaper> make; private readonly string name; private static int lastKind;
        /// <param name="each">what there can be several of ("member"); null: the report has no choice</param>
        public ReportForm(Image icon, string name, string each, Func<bool, ReportPaper> make)
            : base(icon, "Report", "The calculation step by step, with formulas, numbers and clauses, for the appendix of your own report.", 460, 0)
        {
            this.make = make; this.name = name; Card c = Step("Report", null);
            if (each != null) { what.Items.AddRange(new object[] { "The worst " + each + ", all in one table", "Every " + each + " in full" }); what.SelectedIndex = 0; c.Put(new Field("Calculation of", what, null, null, 120, 290)); }
            kind.Items.AddRange(new object[] { "PDF", "LaTeX for Overleaf (.tex and pictures)", "Web page (.html)" }); kind.SelectedIndex = lastKind; c.Put(new Field("File", kind, null, "LaTeX needs the packages amsmath, booktabs, longtable and graphicx.", 120, 290)); Ok.Text = "Save..."; Ok.Click += delegate { Go(); };
        }
        private void Go()
        {
            DialogResult = DialogResult.None; string end = new[] { "pdf", "tex", "html" }[kind.SelectedIndex]; lastKind = kind.SelectedIndex;
            using (SaveFileDialog d = new SaveFileDialog { Filter = new[] { "PDF (*.pdf)|*.pdf", "LaTeX (*.tex)|*.tex", "Web page (*.html)|*.html" }[kind.SelectedIndex], FileName = name + "." + end, DefaultExt = end, AddExtension = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return; string file = Path.ChangeExtension(d.FileName, end);
                try
                {
                    Cursor = Cursors.WaitCursor; Outcome = "Making the report..."; Refresh(); string remark, made = make(what.Items.Count > 0 && what.SelectedIndex == 1).Save(file, out remark); try { System.Diagnostics.Process.Start(made); } catch { }
                    if (remark.Length > 0) Kit.Say(this, null, "Report", "Saved: " + Path.GetFileName(made), remark, Tone.Info); DialogResult = DialogResult.OK;
                }
                catch (IOException ex) { Outcome = "The file could not be written. Is it open in another program? " + ex.Message; }
                catch (UnauthorizedAccessException ex) { Outcome = ex.Message; }
                catch (Exception ex) { Outcome = ex.Message; }
                finally { Cursor = Cursors.Default; }
            }
        }
        /// <summary>A name for the file: that of the model and of the tool.</summary>
        public static string NameFor(string model, string tool) { return (string.IsNullOrEmpty(model) ? "" : Path.GetFileNameWithoutExtension(model) + "-") + tool; }
    }
}
