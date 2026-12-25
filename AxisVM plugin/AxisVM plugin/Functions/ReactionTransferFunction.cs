using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>Reaction transfer: the window, then the run, then what it did.</summary>
    public static class ReactionTransferFunction
    {
        private const string Title = "Reaction transfer";

        public static int Execute(IAxisVMApplication axisApp)
        {
            Bitmap icon = ModelScene.Icon("ReactionTransfer");
            try
            {
                if (axisApp.Models.Count == 0)
                {
                    Kit.Say(null, icon, Title, "No model is open", "Open the model with the results first.", Tone.Info);
                    return 0;
                }
                IAxisVMModel model = axisApp.Models.Item[1];
                if (string.IsNullOrEmpty(model.FileName))
                {
                    Kit.Say(null, icon, Title, "This model has no file yet", "Save it in AxisVM first, then start this tool again.", Tone.Info);
                    return 0;
                }

                Scene3 context = new Scene3();
                ModelScene.AddContext(model, context, new System.Collections.Generic.HashSet<int>());
                Array selected; int supports = 0;
                model.NodalSupports.GetSelectedItemIds(out selected);
                if (selected != null) supports = selected.Length;
                if (supports == 0)
                {
                    // the nodes of supports count as well
                    ReactionTransferLogic.Look(model, new ReactionTransferSettings(), context);
                    supports = context.Marks.Count;
                }
                if (supports == 0)
                {
                    Kit.Say(null, icon, Title, "No support is selected", "Select the nodal supports, or their nodes, whose reactions you want to take along. Then start this tool again.", Tone.Info);
                    return 0;
                }

                ReactionTransferSettings settings;
                using (ReactionTransferForm form = new ReactionTransferForm(model.FileName, supports, delegate(ReactionTransferSettings s) { return ReactionTransferLogic.Look(model, s, context); }))
                {
                    if (form.ShowDialog() != DialogResult.OK) return 1;
                    settings = form.Settings;
                }
                if (settings.ModifyExistingFile && !Kit.Sure(null, icon, Title, "Add the reactions to this existing model?",
                    settings.TargetFilePath + "\n\nA backup with the date in its name is written next to it first, and nothing in it is deleted. AxisVM switches to that model when this finishes.", "Add them")) return 1;

                // The preview belongs to the source; the result page shows the same arrows, now loads in the target.
                ReactionTransferLogic.Preview shown = ReactionTransferLogic.Look(model, settings, context);
                shown.Select(0);
                ReactionTransferLogic.TransferResult r = ReactionTransferLogic.ExecuteTransfer(model, settings);
                using (ResultForm f = new ResultForm(icon, Title,
                    r.Loads > 0 ? "Made " + Kit.Count(r.Loads, "point load", "point loads") + " in " + Path.GetFileName(r.File) + ". That model is open now." : "No load was made in " + Path.GetFileName(r.File) + ".",
                    r.Loads == 0 ? Tone.Warn : r.Notes.Count > 0 ? Tone.Info : Tone.Good, r.Facts, r.Notes, r.Loads > 0 ? shown.Scene : null)) f.ShowDialog();
                return 1;
            }
            catch (ReactionTransferLogic.TransferStopped stop)
            {
                Kit.Say(null, icon, Title, "Not transferred", stop.Message, Tone.Warn);
                return 0;
            }
            catch (Exception ex)
            {
                Kit.Say(null, icon, Title, "Reaction transfer stopped", ex.Message, Tone.Bad);
                return -1;
            }
        }
    }
}
