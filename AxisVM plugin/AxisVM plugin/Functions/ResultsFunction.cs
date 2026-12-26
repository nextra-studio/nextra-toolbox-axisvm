using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Results;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>"Results": the window with every result of the model, and the results file for Rhino.</summary>
    public static class ResultsFunction
    {
        private const string Title = "Results";
        private static System.Drawing.Image Icon { get { return ModelScene.Icon("Results"); } }
        private static ResultsForm open; private static string lastFile = "";

        private sealed class HandleOwner : IWin32Window { private readonly IntPtr h; public HandleOwner(int handle) { h = new IntPtr(handle); } public IntPtr Handle { get { return h; } } }

        public static int Execute(IAxisVMApplication app, int ownerHandle)
        {
            try
            {
                IAxisVMModel model = app.Models.Item[1];
                if (model == null) { Kit.Say(null, Icon, Title, "No model is open", "Open or make a model in AxisVM first.", Tone.Info); return -1; }
                LiveResults source = new LiveResults(model);
                if (source.Cases.Count == 0)
                {
                    // Without an analysis there still are the members with their sections and materials.
                    IWin32Window window = ownerHandle != 0 ? new HandleOwner(ownerHandle) : null;
                    if (source.Model.Count == 0) { Kit.Say(window, Icon, Title, "This model is empty", "Draw or import members and surfaces first.", Tone.Info); return -1; }
                    string done = ToRhino(source, window); Kit.Say(window, Icon, Title, "No results yet", done + " To see results, run the linear or nonlinear analysis in AxisVM and open this window again.", Tone.Info);
                    return 1;
                }
                if (open != null && !open.IsDisposed) open.Close();
                IWin32Window owner = ownerHandle != 0 ? new HandleOwner(ownerHandle) : null;
                open = new ResultsForm(Icon, source, new ResultHost
                {
                    Program = "AxisVM", Select = e => Select(model, e), Selected = e => Selected(model, e),
                    MoreText = "Send to Rhino", More = () => ToRhino(source, open)
                }) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(80, 60) };
                if (owner != null) open.Show(owner); else open.Show();
                return 1;
            }
            catch (Exception ex) { Kit.Say(null, Icon, Title, "The results could not be shown", ex.Message, Tone.Bad); return -1; }
        }

        /// <summary>Asks what to write and where; returns the sentence for the window.</summary>
        private static string ToRhino(LiveResults source, IWin32Window owner)
        {
            string folder = ""; try { folder = Path.GetDirectoryName(source.Source.FileName ?? "") ?? ""; } catch { }
            string path = lastFile.Length > 0 ? lastFile : Path.Combine(folder.Length > 0 ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), source.Name + ResultFile.Extension);
            using (ResultsToRhinoForm f = new ResultsToRhinoForm(Icon, source, path))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return "Nothing was sent.";
                int rows = Write(source, f.FilePath, f.Kinds, f.Cases); lastFile = f.FilePath;
                return (rows > 0 ? Kit.Count(rows, "row", "rows") : "Members, sections and materials") + " written to " + Path.GetFileName(f.FilePath) + ". In Rhino, run AxResults." + (PropertyReader.Problems.Count > 0 ? " Not read: " + string.Join("; ", PropertyReader.Problems.Take(3)) : "");
            }
        }

        /// <summary>Writes the results file. Also called by the live checks and the assistant tools.</summary>
        public static int Write(LiveResults source, string path, IEnumerable<ResultKind> kinds, IEnumerable<ResultCase> cases)
        {
            List<ResultCase> of = cases.ToList();
            return ResultFile.Write(path, source.Name, "AxisVM", source.Model, source.Properties, kinds.SelectMany(k => of.Select(c => source.Table(k, c))).ToList());
        }

        private static void Select(IAxisVMModel m, List<ResultElement> elements)
        {
            const ELongBoolean yes = ELongBoolean.lbTrue;
            try
            {
                m.SelectAll(ELongBoolean.lbFalse);
                foreach (ResultElement e in elements)
                {
                    if (e.What == "node") m.Nodes.set_Selected(e.Id, yes);
                    else if (e.What == "line") m.Lines.set_Selected(e.Id, yes);
                    else if (e.What == "domain") m.Domains.set_Selected(e.Id, yes);
                    else if (e.Domain > 0) m.Domains.set_Selected(e.Domain, yes);
                }
                m.Refresh();
            }
            catch (Exception ex) { Kit.Say(null, Icon, Title, "The selection could not be changed", ex.Message, Tone.Warn); }
        }

        private static HashSet<ResultElement> Selected(IAxisVMModel m, List<ResultElement> elements)
        {
            HashSet<ResultElement> on = new HashSet<ResultElement>(); Dictionary<string, bool> asked = new Dictionary<string, bool>();
            foreach (ResultElement e in elements)
            {
                string what = e.What == "surface" ? "domain" : e.What; int id = e.What == "surface" ? e.Domain : e.Id; bool yes;
                if (!asked.TryGetValue(what + id, out yes))
                {
                    try { yes = (what == "node" ? m.Nodes.get_Selected(id) : what == "line" ? m.Lines.get_Selected(id) : m.Domains.get_Selected(id)) == ELongBoolean.lbTrue; } catch { yes = false; }
                    asked[what + id] = yes;
                }
                if (yes) on.Add(e);
            }
            return on;
        }
    }
}
