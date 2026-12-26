using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Results;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>What goes into the results file for Rhino and Grasshopper: which results, which load cases, which file.</summary>
    internal sealed class ResultsToRhinoForm : KitForm
    {
        private readonly LiveResults source; private readonly CheckedListBox kinds, cases; private readonly TextBox path; private readonly Field pathField;

        public ResultsToRhinoForm(Image icon, LiveResults source, string file)
            : base(icon, "Results to Rhino", "Writes the results into a file that Rhino and Grasshopper read. The AxisVM model is not changed.", 560, 0)
        {
            this.source = source;
            Card a = Step("Results", null); kinds = a.Put(List(150)); foreach (ResultKind k in source.Kinds) kinds.Items.Add(k.Name, true);
            Card b = Step("Load cases and combinations", null); cases = b.Put(List(170));
            foreach (ResultCase c in source.Cases) cases.Items.Add(c.Title, source.Cases.Count <= 12);
            if (cases.Items.Count > 0 && cases.CheckedItems.Count == 0) cases.SetItemChecked(0, true);
            KitButton all = new KitButton("All", Look.Quiet), none = new KitButton("None", Look.Quiet);
            all.Click += delegate { for (int i = 0; i < cases.Items.Count; i++) cases.SetItemChecked(i, true); };
            none.Click += delegate { for (int i = 0; i < cases.Items.Count; i++) cases.SetItemChecked(i, false); };
            b.Put(new ButtonRow(all, none));
            bool any = source.Cases.Count > 0; Stack.Show(a, any); Stack.Show(b, any);   // no analysis: only members, sections and materials
            Card f = Step("File", "Keep it beside the Rhino file, with the same name: AxResults then finds it by itself.");
            path = new TextBox { Text = file }; KitButton browse = new KitButton("Browse...", Look.Quiet);
            pathField = f.Put(new Field("Results file", path, null, null, 100, 300, browse));
            browse.Click += delegate
            {
                using (SaveFileDialog d = new SaveFileDialog { Filter = "Results for Rhino (*" + ResultFile.Extension + ")|*" + ResultFile.Extension, FileName = Path.GetFileName(path.Text), OverwritePrompt = false })
                {
                    try { d.InitialDirectory = Path.GetDirectoryName(path.Text); } catch (ArgumentException) { }
                    if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.FileName;
                }
            };
            Ok.Text = "Write results"; Outcome = (any ? "" : "There are no results yet: the file gets the members with their sections and materials. ") + "An older results file of this name is replaced.";
            Ok.Click += delegate { Check(); };
        }

        private static CheckedListBox List(int height) { return new CheckedListBox { CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, Font = Kit.Body, ForeColor = Kit.Ink, Height = Kit.S(height) }; }

        public string FilePath { get { return path.Text.Trim(); } }
        public List<ResultKind> Kinds { get { return kinds.CheckedIndices.Cast<int>().Select(i => source.Kinds[i]).ToList(); } }
        public List<ResultCase> Cases { get { return cases.CheckedIndices.Cast<int>().Select(i => source.Cases[i]).ToList(); } }

        private void Check()
        {
            pathField.Error = null; string folder = "";
            try { folder = Path.GetDirectoryName(FilePath) ?? ""; } catch (ArgumentException) { }
            if (source.Cases.Count > 0 && kinds.CheckedItems.Count == 0) { Fail(kinds, "Tick at least one result."); return; }
            if (source.Cases.Count > 0 && cases.CheckedItems.Count == 0) { Fail(cases, "Tick at least one load case."); return; }
            if (!Directory.Exists(folder)) { Fail(path, "This folder does not exist."); return; }
            if (!FilePath.EndsWith(ResultFile.Extension, StringComparison.OrdinalIgnoreCase)) path.Text = Path.Combine(folder, Path.GetFileNameWithoutExtension(FilePath) + ResultFile.Extension);
            DialogResult = DialogResult.OK;
        }
    }
}
