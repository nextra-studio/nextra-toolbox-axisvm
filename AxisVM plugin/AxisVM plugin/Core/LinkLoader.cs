using System;
using System.Collections.Generic;
using AxisVM;

namespace AxisVM_plugin.Core
{
    /// <summary>What one "Load from Rhino" did.</summary>
    public class LinkLoadResult
    {
        public RhinoModel Rhino;
        public ImportOptions Options;
        public ImportStats Stats;
        /// <summary>What "only changes" decided (null when it was off).</summary>
        public LinkDiffPlan Plan;
    }

    /// <summary>
    /// "Load from Rhino" from a live link file: read Rhino's section, decide what to rebuild (all of it, or with "only
    /// changes" what LinkDiff finds), build it, and record in the axisvm section what AxisVM is now in line with -
    /// including every object's signature for the next "only changes" load. The add-on and the live checks both run this.
    /// The caller records the undo step; the builder holds BeginUpdate itself.
    /// </summary>
    public static class LinkLoader
    {
        /// <param name="replace">Update what an earlier load of this file built (false: build a second copy).</param>
        /// <param name="onlyChanges">With <paramref name="replace"/>: rebuild only what changed (link files only - a plain
        /// AxExport file is Rhino's own export and gets no record written into it, so it is always replaced whole).</param>
        public static LinkLoadResult Load(IAxisVMApplication app, IAxisVMModel model, string linkPath, ImportOptions opt, bool replace, bool onlyChanges,
                                          List<string> notes, Action<string> log = null, string stopAfter = null)
        {
            LinkState.RestoreMarks(model);
            JsonValue root = LinkFile.Read(linkPath);
            RhinoModel rhino = RhinoModel.FromJson(root, notes);
            foreach (string w in rhino.ExportWarnings) notes.Add("Rhino export warning: " + w);
            bool isLink = LinkFile.IsLink(root);

            opt.SourcePath = linkPath;
            opt.LinkKey = AxisModelBuilder.ResolveKey(model, linkPath, root);
            opt.PreviousLibrary = RhinoLinkSender.ReadLibrary(root);
            opt.ReplacePrevious = replace;
            opt.RhinoKnownGuids = LinkFile.RhinoKnownGuids(root);
            opt.AdoptedPanels = RhinoLinkSender.AdoptedPanels(root);

            Dictionary<string, string> sigs;
            string settings;
            LinkDiffPlan plan = null;
            RhinoModel build = rhino;
            if (replace && onlyChanges)
            {
                plan = PlanFor(model, linkPath, root, rhino, opt, out sigs, out settings);
                notes.AddRange(plan.Notes);
                if (!plan.Everything)
                {
                    opt.Diff = plan;
                    build = plan.Subset(rhino);
                }
            }
            else Sign(root, opt, out sigs, out settings);

            // Run even when nothing changed: the library (load cases, combinations) is synchronised on every load.
            AxisModelBuilder builder = new AxisModelBuilder(app, model, build, opt, notes) { Log = log, StopAfter = stopAfter };
            builder.Run();

            if (!opt.DryRun && isLink)
            {
                Dictionary<int, string> panels = new Dictionary<int, string>(builder.Stats.PanelGuids);
                if (plan != null && !plan.Everything) foreach (KeyValuePair<int, string> kv in plan.KeptPanels) panels[kv.Key] = kv.Value;
                // Not complete in AxisVM: its record differs from Rhino's, so the next "only changes" load tries it again.
                foreach (string g in builder.Stats.Incomplete) if (sigs.ContainsKey(g)) sigs[g] += "\nincomplete=1";
                RhinoLinkSender.MarkLoaded(model, linkPath, LinkFile.Get(root[LinkFile.RhinoSection], "sent"), sigs, settings, panels,
                    plan != null && !plan.Everything ? plan.Build : null, true, opt.LinkKey, CatalogResolver.LibrarySignatures(rhino.Library));
            }
            if (!opt.DryRun) LinkState.RememberLines(model);
            return new LinkLoadResult { Rhino = rhino, Options = opt, Stats = builder.Stats, Plan = plan };
        }

        /// <summary>The length unit Rhino wrote into the file (forces in kN). Null when the file does not say it or AxisVM's list has no such unit.</summary>
        public static AxUnits UnitsOf(string path)
        {
            string unit = LinkFile.Get(LinkFile.RhinoPart(LinkFile.Read(path))["source"], "unitSystem");
            int i = string.IsNullOrEmpty(unit) ? -1 : AxUnits.LengthIndexFromRhinoName(unit);
            return i < 0 ? null : new AxUnits { LengthToM = AxUnits.LengthUnitFactors[i], LengthName = AxUnits.LengthUnitNames[i] };
        }

        /// <summary>What an "only changes" load of this file would do now. Changes neither the file nor the model (marks a mesh cost are put back).</summary>
        public static LinkDiffPlan Preview(IAxisVMModel model, string linkPath, AxUnits units, double toleranceM)
        {
            LinkState.RestoreMarks(model);
            JsonValue root = LinkFile.Read(linkPath);
            ImportOptions opt = new ImportOptions
            {
                Units = units, MergeToleranceM = toleranceM, SourcePath = linkPath,
                RhinoKnownGuids = LinkFile.RhinoKnownGuids(root), AdoptedPanels = RhinoLinkSender.AdoptedPanels(root)
            };
            Dictionary<string, string> sigs;
            string settings;
            return PlanFor(model, linkPath, root, RhinoModel.FromJson(root, new List<string>()), opt, out sigs, out settings);
        }

        private static void Sign(JsonValue root, ImportOptions opt, out Dictionary<string, string> sigs, out string settings)
        {
            sigs = LinkSignature.All(LinkFile.RhinoPart(root), opt.Units.LengthToM);
            settings = LinkSignature.Settings(opt.Units, opt.MergeToleranceM);
        }

        private static LinkDiffPlan PlanFor(IAxisVMModel model, string linkPath, JsonValue root, RhinoModel rhino, ImportOptions opt, out Dictionary<string, string> sigs, out string settings)
        {
            Sign(root, opt, out sigs, out settings);
            if (!LinkFile.IsLink(root))
                return new LinkDiffPlan { Everything = true, Reason = "a file from AxExport keeps no record of the last load; AxLink does" };

            Dictionary<string, string> previous;
            string previousSettings;
            Dictionary<int, string> panelGuids;
            HashSet<string> built;
            RhinoLinkSender.ReadRecord(root, out previous, out previousSettings, out panelGuids, out built);
            return AxisModelBuilder.PlanDiff(model, rhino, new LinkDiffInput
            {
                Key = AxisModelBuilder.ResolveKey(model, linkPath, root), Signatures = sigs, Previous = previous, Settings = settings,
                PreviousSettings = previousSettings, RhinoKnows = opt.RhinoKnownGuids, AdoptedPanels = opt.AdoptedPanels,
                PanelGuids = panelGuids, PreviousBuilt = built, Units = opt.Units, ToleranceM = opt.MergeToleranceM
            });
        }
    }
}
