using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;
using Color3 = System.Windows.Media.Color;

namespace AxisVM_plugin.Functions
{
    /// <summary>
    /// Add-on entry point: reads the selection, asks which operation to run, runs it inside a single
    /// BeginUpdate / EndUpdate pair and reports the outcome. The operations themselves live in
    /// <see cref="LoadPanelOps"/>.
    /// </summary>
    public static class LoadPanelToolsLogic
    {
        private const string Title = "Load panel tools";

        /// <summary>The command: the window, then the run, then what it did.</summary>
        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("LoadPanelTools");
            try
            {
                IAxisVMModel model = app.Models.Item[1];
                if (model == null) return -1;

                List<int> panels = LoadPanelOps.SelectedPanelUids(model), domains = LoadPanelOps.SelectedDomainIds(model), lines = LoadPanelOps.SelectedLineUids(model);
                if (panels.Count == 0 && domains.Count == 0)
                {
                    Kit.Say(null, icon, Title, "Nothing is selected", "Select load panels or domains in AxisVM. To split panels, select the cutting lines as well. Then start this tool again.", Tone.Info);
                    return 0;
                }

                string material;
                int materialId = LoadPanelOps.FindDefaultMaterial(model, out material);
                string defaults = "a shell of " + (LoadPanelOps.DefaultThicknessM * 1000).ToString("0") + " mm in " + (material ?? "no material yet: add one to the model first");
                LoadPanelOperation operation; bool delete;
                using (LoadPanelToolsForm form = new LoadPanelToolsForm(defaults, panels.Count, domains.Count, lines.Count, Before(model, panels, domains, lines)))
                {
                    if (form.ShowDialog() != DialogResult.OK) return 1;
                    operation = form.Operation; delete = form.DeleteOriginal;
                }

                LoadPanelOpResult r = Run(model, operation, panels, domains, lines, materialId, delete);
                using (ResultForm f = new ResultForm(icon, Title, Headline(operation, r), r.Converted == 0 ? Tone.Warn : r.Notes.Count == 0 ? Tone.Good : Tone.Info, Facts(operation, r), r.Notes, After(model, operation, r)))
                    f.ShowDialog();
            }
            catch (Exception ex)
            {
                Kit.Say(null, icon, Title, "Load panel tools stopped", ex.Message, Tone.Bad);
                return 0;
            }
            return 1;
        }

        /// <summary>One operation on the given objects. No windows.</summary>
        internal static LoadPanelOpResult Run(IAxisVMModel model, LoadPanelOperation operation, List<int> panels, List<int> domains, List<int> lines, int materialId, bool delete)
        {
            ModelScene.UndoStep(model, "Load panel tools");
            model.BeginUpdate();
            try
            {
                switch (operation)
                {
                    case LoadPanelOperation.PanelToDomain: return LoadPanelOps.PanelsToDomains(model, panels, materialId, delete);
                    case LoadPanelOperation.DomainToPanel: return LoadPanelOps.DomainsToPanels(model, domains, delete);
                    case LoadPanelOperation.MergePanels: return LoadPanelOps.MergePanels(model, panels);
                    default: return LoadPanelOps.SplitPanels(model, panels, lines);
                }
            }
            finally
            {
                model.EndUpdate();
                try { model.Refresh(); } catch { }
            }
        }

        private static Scene3 Before(IAxisVMModel model, List<int> panels, List<int> domains, List<int> lineUids)
        {
            List<int> ids = new List<int>();
            foreach (int uid in lineUids) { int id = model.Lines.get_IndexOfUID(uid); if (id > 0) ids.Add(id); }
            Scene3 s = ModelScene.Lines(model, ids, Scene3.Orange);
            foreach (int uid in panels) { Plate3 p = ModelScene.Panel(model, uid); if (p != null) s.Plates.Add(p); }
            foreach (int id in domains) { Plate3 p = ModelScene.Domain(model, id); if (p != null) s.Plates.Add(p); }
            if (panels.Count > 0) s.Key.Add(new KeyValuePair<Color3, string>(Scene3.Blue, "load panel"));
            if (domains.Count > 0) s.Key.Add(new KeyValuePair<Color3, string>(Scene3.Green, "domain"));
            if (ids.Count > 0) s.Key.Add(new KeyValuePair<Color3, string>(Scene3.Orange, "selected line"));
            return s;
        }

        private static Scene3 After(IAxisVMModel model, LoadPanelOperation operation, LoadPanelOpResult r)
        {
            Scene3 s = new Scene3();
            foreach (int id in r.Created) { Plate3 p = operation == LoadPanelOperation.PanelToDomain ? ModelScene.Domain(model, id) : ModelScene.Panel(model, id); if (p != null) s.Plates.Add(p); }
            if (s.Plates.Count == 0) return null;
            ModelScene.AddContext(model, s, new HashSet<int>());
            return s;
        }

        private static string Headline(LoadPanelOperation operation, LoadPanelOpResult r)
        {
            if (r.Converted == 0) return "Nothing was changed.";
            switch (operation)
            {
                case LoadPanelOperation.PanelToDomain: return "Made " + Kit.Count(r.Converted, "domain", "domains") + " from the load panels.";
                case LoadPanelOperation.DomainToPanel: return "Made " + Kit.Count(r.Converted, "load panel", "load panels") + " from the domains.";
                case LoadPanelOperation.MergePanels: return "Merged " + Kit.Count(r.Converted, "panel", "panels") + " into " + r.Created.Count + ".";
                default: return "Split " + Kit.Count(r.Converted, "panel", "panels") + " into " + r.PiecesCreated + " parts.";
            }
        }

        private static List<KeyValuePair<string, string>> Facts(LoadPanelOperation operation, LoadPanelOpResult r)
        {
            List<KeyValuePair<string, string>> f = new List<KeyValuePair<string, string>>();
            bool toDomain = operation == LoadPanelOperation.PanelToDomain;
            f.Add(new KeyValuePair<string, string>((operation == LoadPanelOperation.SplitPanelByLines ? r.PiecesCreated : r.Created.Count).ToString(), toDomain ? "domains made" : "panels made"));
            if (r.Deleted > 0) f.Add(new KeyValuePair<string, string>(r.Deleted.ToString(), "originals deleted"));
            if (r.SplittersUsed > 0) f.Add(new KeyValuePair<string, string>(r.SplittersUsed.ToString(), "cuts made"));
            if (r.LoadsCopied > 0) f.Add(new KeyValuePair<string, string>(r.LoadsCopied.ToString(), "loads moved along"));
            return f;
        }
    }
}
