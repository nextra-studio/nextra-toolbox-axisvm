using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace Nextra.Assistant.Tools
{
    public sealed class ReactionTransfer : Tool
    {
        public ReactionTransfer()
        {
            Name = "reaction_transfer"; Group = "4. Between models"; Writes = true; Seconds = 600; Line = "Take the reactions of nodal supports to another model as point loads, for example from a building to its foundation; each load case stays its own.";
            Words = "reaction reactions transfer support foundation other model file point loads nodal load export";
            Args = new[]
            {
                new Arg("target", Kind.File, "The other model, a whole path ending in .axs.").Need(), Arg.Ids("supports", "supports"), Arg.Choice("mode", "new: a copy of this model with only what is selected, and the loads. existing: add the loads to a model that is there, at the same coordinates.", "new", "existing").Or("new"),
                Arg.Choice("results", "Which results.", "linear", "nonlinear").Or("linear"), new Arg("keep_supports", Kind.Flag, "new only: take the supports along as well.").Or("false"),
                new Arg("tolerance_mm", Kind.Number, "existing only: a node this near is the same place.").Or("10").Between(0, 1000), new Arg("replace_file", Kind.Flag, "new only: replace a file that exists.").Or("false"), Arg.DryRun("true: only list the reactions.")
            };
            Examples = new[] { new Example("See the reactions first", "{\"target\": \"C:\\\\Projects\\\\Foundation.axs\", \"supports\": \"all\", \"dry_run\": true}"), new Example("Add them to a model that exists", "{\"target\": \"C:\\\\Projects\\\\Foundation.axs\", \"supports\": \"all\", \"mode\": \"existing\"}") };
            Notes = new[] { "This model is saved first, and AxisVM has the OTHER model open afterwards. undo does not bring this one back: open its file again.", "mode existing writes a backup with the date in its name next to the target.", "supports as numbers changes the selection in AxisVM to these supports." };
        }

        public override void Run(Call c)
        {
            IAxisVMModel m = c.Model; string target = c.File("target", true), source = Host.FileOf(c.App); bool existing = c.Str("mode") == "existing";
            if (!target.EndsWith(".axs", StringComparison.OrdinalIgnoreCase)) throw new Problem("target must end in .axs.");
            if (source.Length == 0) throw new Problem("This model has no file yet. Ask the person to save it in AxisVM first.");
            if (existing && !File.Exists(target)) throw new Problem("There is no file " + target + "; use mode new to make it.");
            if (!existing && File.Exists(target) && !c.Flag("replace_file") && !c.Flag("dry_run")) throw new Problem(target + " exists already. Give another name, use mode existing to add to it, or replace_file: true to lose what is in it.");
            List<int> ids = c.Ids("supports"), before = Model3.Selected(m, "supports");
            ReactionTransferSettings s = new ReactionTransferSettings { TargetFilePath = target, ModifyExistingFile = existing, TransferSupports = c.Flag("keep_supports"), ResultType = c.Str("results") == "nonlinear" ? 1 : 0, NodeMatchToleranceM = c.Num("tolerance_mm") / 1000 };
            if (c.Has("supports")) { m.SelectAll(ELongBoolean.lbFalse); foreach (int i in ids) Model3.Select(m, "supports", i); }   // the function works on the selection, as the button does

            ReactionTransferLogic.Preview p = ReactionTransferLogic.Look(m, s, new Scene3());
            if (p.Count == 0) throw new Problem("These supports have no " + c.Str("results") + " reactions. Run the analysis in AxisVM first.");
            List<string[]> rows = new List<string[]>();
            for (int i = 0; i < p.Cases.Count; i++) rows.Add(new[] { p.Cases[i], p.PerCase[i].Count.ToString(), Call.Force(p.PerCase[i].Sum(r => r.Forces.Rx)), Call.Force(p.PerCase[i].Sum(r => r.Forces.Ry)), Call.Force(p.PerCase[i].Sum(r => r.Forces.Rz)) });
            c.Table(new[] { "load case", "supports", "sum X kN", "sum Y kN", "sum Z kN" }, rows, 60);
            if (c.Flag("dry_run")) { c.Say("Nothing was written."); return; }
            try
            {
                ReactionTransferLogic.TransferResult r = ReactionTransferLogic.ExecuteTransfer(m, s);
                c.Say("Made " + Call.Count(r.Loads, "point load", "point loads") + " in " + r.File + "."); foreach (var f in r.Facts) c.Say("  " + f.Key + " " + f.Value); if (!string.IsNullOrEmpty(r.Backup)) c.Say("Backup: " + r.Backup); c.Notes(r.Notes);
                c.Say("AxisVM has " + Path.GetFileName(r.File) + " open now, not " + Path.GetFileName(source) + ".");
            }
            catch (ReactionTransferLogic.TransferStopped stop) { throw new Problem(stop.Message + " Open now: " + Host.FileOf(c.App)); }
        }
    }
}
