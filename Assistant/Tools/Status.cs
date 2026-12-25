using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Results;

namespace Nextra.Assistant.Tools
{
    public sealed class Status : Tool
    {
        public Status()
        {
            Name = "status"; Group = "1. The open model"; Line = "What is open in AxisVM: file, size, load cases, selection and which results there are."; Words = "open instance file which version start selected";
            Examples = new[] { new Example("Look first", "{}") };
        }

        public override void Run(Call c)
        {
            IAxisVMModel m = c.Model; string file = Host.FileOf(c.App);
            c.Say("AxisVM " + c.App.Version + ", process " + Host.PidOf(c.App) + ", " + (file.Length > 0 ? file : "model not saved yet") + (m.Modified == ELongBoolean.lbTrue ? " (has unsaved changes)" : ""));
            if (Host.Open().Count > 1) c.Say("Other AxisVMs are open as well; this session stays with this one.");
            c.Say("Nodes " + m.Nodes.Count + ", lines " + m.Lines.Count + ", members " + m.Members.Count + ", domains " + m.Domains.Count + ", load panels " + m.LoadPanels.Count + ", nodal supports " + m.NodalSupports.Count + ", line supports " + m.LineSupports.Count);
            c.Say("Load cases: " + Names(m.LoadCases.Count, i => m.LoadCases.get_Name(i))); c.Say("Combinations: " + Names(m.LoadCombinations.Count, i => m.LoadCombinations.get_Name(i)));
            c.Say("Selected: " + Join(new[] { "lines", "members", "nodes", "panels", "domains", "supports" }.Select(o => new KeyValuePair<string, List<int>>(o, Model3.Selected(m, o))).Where(x => x.Value.Count > 0).Select(x => x.Key + " " + Short(x.Value))));
            ModelResults r = new ModelResults(m); int linear = r.Cases(false).Count; List<ResultCase> non = r.Cases(true);
            c.Say(linear + non.Count == 0 ? "Results: none. The analysis has to be run in AxisVM first." : "Results: " + (linear > 0 ? "linear for " + Call.Count(linear, "case", "cases") : "") + (linear > 0 && non.Count > 0 ? ", " : "") + (non.Count > 0 ? "nonlinear for " + Call.Count(non.Count, "case", "cases") : ""));
            foreach (ResultCase n in non.Where(x => x.Warning.Length > 0)) c.Say("Note: " + n.Warning);
            if (file.Length > 0) foreach (string f in Directory.GetFiles(Path.GetDirectoryName(file), "*.axlink.json").Take(5)) c.Say("Rhino link file beside the model: " + f);
        }
        private static string Names(int n, System.Func<int, string> name) { return n <= 0 ? "none" : string.Join(", ", Enumerable.Range(1, System.Math.Min(n, 25)).Select(name)) + (n > 25 ? " and " + (n - 25) + " more" : ""); }
        private static string Join(IEnumerable<string> s) { string j = string.Join("; ", s); return j.Length == 0 ? "nothing" : j; }
        internal static string Short(List<int> ids) { return string.Join(",", ids.Take(20)) + (ids.Count > 20 ? " ... (" + ids.Count + ")" : ""); }
    }
}
