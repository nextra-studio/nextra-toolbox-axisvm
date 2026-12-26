using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Nextra.Results;
using Nextra.Ui;

namespace AxisBridge.Results
{
    /// <summary>Which results and properties go on the Rhino objects as attributes, and on which objects.</summary>
    internal sealed class ResultAttributesForm : KitForm
    {
        private readonly ResultFile file; private readonly CheckedListBox kinds = List(130), cases = List(130);
        private readonly Tick extremes, each, properties, selected; private readonly Words sample; private readonly int linked;
        public bool Remove { get; private set; }

        public ResultAttributesForm(ResultFile file, int linked, int chosen)
            : base(null, "Results as attributes", "Writes values from AxisVM on the Rhino objects, as attribute user text. Nothing is changed for AxisVM.", 600, 0)
        {
            this.file = file; this.linked = linked; bool any = file.Cases.Count > 0;
            Card a = Step("Properties", null);
            properties = a.Put(new Tick("Section, material and stiffness (EA, EI, GA ...)", null) { Checked = file.Properties.Count > 0, Enabled = file.Properties.Count > 0 });
            if (file.Properties.Count == 0) a.Put(new Words("This file was written by an older toolbox. Send the results again from AxisVM to get the properties.", Kit.Small, Kit.Faint));
            Card b = Step("Results", null); b.Put(kinds); foreach (ResultKind k in file.Kinds) kinds.Items.Add(k.Name, k.Key == "line_forces" || k.Key == "line_displacements" || k.Key == "surface_forces" || k.Key.EndsWith("reactions"));
            extremes = b.Put(new Tick("The largest and smallest over the load cases, and which case and place they come from", null) { Checked = true });
            each = b.Put(new Tick("Every load case and combination by itself as well", null));
            Card c = Step("Load cases and combinations", null); c.Put(cases); foreach (ResultCase x in file.Cases) cases.Items.Add(x.Title, true);
            KitButton all = new KitButton("All", Look.Quiet), none = new KitButton("None", Look.Quiet), uls = new KitButton("ULS", Look.Quiet), sls = new KitButton("SLS", Look.Quiet);
            Action<Func<ResultCase, bool>> tick = which => { for (int i = 0; i < cases.Items.Count; i++) cases.SetItemChecked(i, which(file.Cases[i])); };
            all.Click += delegate { tick(x => true); }; none.Click += delegate { tick(x => false); }; uls.Click += delegate { tick(x => x.Group == "ULS"); }; sls.Click += delegate { tick(x => x.Group == "SLS"); };
            c.Put(new ButtonRow(all, none, uls, sls));
            Stack.Show(b, any); Stack.Show(c, any);
            Card d = Step("Objects", null); selected = d.Put(new Tick("Only the " + chosen + " selected object(s)", null) { Checked = chosen > 0, Enabled = chosen > 0 });
            sample = d.Put(new Words("", Kit.Small, Kit.Faint));
            Ok.Text = "Write on the objects"; Outcome = "Older results on these objects are replaced. One Undo takes it back.";
            KitButton remove = new KitButton("Remove them", Look.Quiet); remove.Click += delegate { Remove = true; DialogResult = DialogResult.OK; }; AddFooterButton(remove);
            Ok.Click += delegate { Check(); };
            // ItemCheck comes before the tick is set
            ItemCheckEventHandler later = delegate { if (IsHandleCreated) BeginInvoke((Action)Count); };
            kinds.ItemCheck += later; cases.ItemCheck += later; foreach (Tick t in new[] { extremes, each, properties, selected }) t.CheckedChanged += delegate { Count(); };
            Shown += delegate { Count(); };
        }

        private static CheckedListBox List(int height) { return new CheckedListBox { CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, Font = Kit.Body, ForeColor = Kit.Ink, Height = Kit.S(height) }; }

        public bool OnlySelected { get { return selected.Checked; } }
        public AttributeChoice Choice
        {
            get
            {
                return new AttributeChoice
                {
                    Kinds = kinds.CheckedIndices.Cast<int>().Select(i => file.Kinds[i]).ToList(), Cases = cases.CheckedIndices.Cast<int>().Select(i => file.Cases[i]).ToList(),
                    Extremes = extremes.Checked, EachCase = each.Checked, Properties = properties.Checked
                };
            }
        }

        /// <summary>The most attributes one object can get: results of members and of surfaces never stand on the same one.</summary>
        private int Most()
        {
            AttributeChoice c = Choice; Func<ResultKind, int> of = k => k.Components.Length * ((c.Extremes ? 4 : 0) + (c.EachCase ? 2 * c.Cases.Count : 0));
            return Math.Max(c.Kinds.Where(k => k.Key.StartsWith("surface")).Sum(of), c.Kinds.Where(k => !k.Key.StartsWith("surface")).Sum(of)) + (c.Properties ? 40 : 0);
        }
        private void Count()
        {
            int n = Most(); sample.Text = "Up to " + n + " attributes on each object, for example  AxRes_Force_My_max_kNm = 45.2" + (n > 500 ? "\nThat is a lot: a large Rhino file becomes slow. Tick fewer cases, or leave out \"every load case\"." : "");
            sample.ForeColor = n > 500 ? Kit.Warn : Kit.Faint;
        }

        private void Check()
        {
            AttributeChoice c = Choice; bool results = c.Kinds.Count > 0 && c.Cases.Count > 0 && (c.Extremes || c.EachCase);
            if (!results && !c.Properties) { Fail(kinds, "Tick the properties, or at least one result and one load case."); return; }
            if (linked == 0) { Fail(sample, "No object of this file stands in these results. Send the model from this Rhino file first (AxLink)."); return; }
            DialogResult = DialogResult.OK;
        }
    }
}
