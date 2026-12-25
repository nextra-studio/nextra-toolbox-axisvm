using System.Collections.Generic;
using System.Linq;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;

namespace Nextra.Assistant.Tools
{
    public sealed class SectionSize : Tool
    {
        public SectionSize()
        {
            Name = "section_size"; Group = "3. Change the model"; Writes = true; Line = "Give rectangular beams, ribs and trusses another width or depth; releases, eccentricity and timber data stay.";
            Words = "section modifier resize width depth height rectangular timber concrete beam";
            Args = new[] { Arg.Ids("lines", "lines"), new Arg("width_mm", Kind.Number, "New width; leave out to keep it.").Between(1, 10000), new Arg("depth_mm", Kind.Number, "New depth; leave out to keep it.").Between(1, 10000), Arg.DryRun() };
            Examples = new[] { new Example("Make beams 1 to 4 300 mm deep", "{\"lines\": \"1-4\", \"depth_mm\": 300}"), new Example("What would happen to the selected beams", "{\"width_mm\": 120, \"depth_mm\": 360, \"dry_run\": true}") };
            Notes = new[] { "Only rectangular sections; a rolled section (IPE, HEA) is left as it is and named in the notes." };
        }

        public override void Run(Call c)
        {
            if (!c.Has("width_mm") && !c.Has("depth_mm")) throw new Problem("Give width_mm, depth_mm or both.");
            List<int> ids = c.Ids("lines"); List<SectionNow> now = SectionModifierFunction.Now(c.Model, ids); SectionChange change = new SectionChange { Width = c.Maybe("width_mm"), Depth = c.Maybe("depth_mm") };
            string to = (c.Has("width_mm") ? Call.F(c.Num("width_mm")) : "same") + " x " + (c.Has("depth_mm") ? Call.F(c.Num("depth_mm")) : "same") + " mm (width x depth)";
            if (c.Flag("dry_run"))
            {
                c.Say("Would change " + Call.Count(now.Count(n => n.Problem == null), "line", "lines") + " to " + to + ". Nothing was changed.");
                c.Table(new[] { "line", "section now", "" }, now.Select(n => new[] { n.LineId.ToString(), n.Name ?? "-", n.Problem == null ? "changes" : "stays: " + n.Problem }), 40);
                return;
            }
            SectionModifierFunction.SectionResult r = SectionModifierFunction.Run(c.Model, ids, change);
            c.Say("Changed " + Call.Count(r.Changed, "line", "lines") + " to " + to + "."); c.Notes(r.Notes);
            if (r.Changed > 0) c.Say("Results of an earlier analysis no longer fit the model. The tool \"undo\" takes this back.");
        }
    }

    public sealed class Undo : Tool
    {
        public Undo()
        {
            Name = "undo"; Group = "3. Change the model"; Writes = true; Line = "Take back the last change in AxisVM, the same as Ctrl+Z there."; Words = "revert back ctrl+z restore mistake";
            Examples = new[] { new Example("Take the last change back", "{}") }; Notes = new[] { "One call is one step, also when the last step was made by the person. Files that were written stay." };
        }
        public override void Run(Call c)
        {
            AxisVM.IAxisVMModel m = c.Model; string before = Size(m); m.Undo(); try { m.Refresh(); } catch { }
            c.Say("One step was taken back. Before: " + before + ". Now: " + Size(m) + ".");
        }
        private static string Size(AxisVM.IAxisVMModel m) { return m.Nodes.Count + " nodes, " + m.Lines.Count + " lines, " + m.Domains.Count + " domains, " + m.LoadPanels.Count + " panels, " + m.Loads.Count + " loads"; }
    }
}
