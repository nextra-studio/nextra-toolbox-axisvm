using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    public class SectionModifierFunction
    {
        private const string Title = "Section size";

        internal sealed class SectionResult { public int Changed; public readonly List<string> Notes = new List<string>(); }

        /// <summary>The command: the window, then the run, then what it did.</summary>
        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("SectionModifier");
            try
            {
                var model = app.Models.Item[1];
                if (model == null) return -1;

                List<int> ids = SelectedLines(model);
                if (ids.Count == 0)
                {
                    Kit.Say(null, icon, Title, "Nothing is selected", "Select rectangular beams, ribs or trusses in AxisVM, then start this tool again.", Tone.Info);
                    return 0;
                }

                SectionChange change;
                using (SectionModifierForm form = new SectionModifierForm(Now(model, ids), ModelScene.Lines(model, ids, Scene3.Quiet)))
                {
                    if (form.ShowDialog() != DialogResult.OK) return 1;
                    change = form.Change;
                }

                SectionResult r = Run(model, ids, change);
                List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(r.Changed.ToString(), "lines changed") };
                if (change.Width.HasValue) facts.Add(new KeyValuePair<string, string>(change.Width.Value.ToString("0.##"), "mm wide"));
                if (change.Depth.HasValue) facts.Add(new KeyValuePair<string, string>(change.Depth.Value.ToString("0.##"), "mm deep"));
                using (ResultForm f = new ResultForm(icon, Title, r.Changed > 0 ? "Changed the section of " + Kit.Count(r.Changed, "line", "lines") + "." : "No section was changed.",
                    r.Notes.Count > 0 ? Tone.Warn : Tone.Good, facts, r.Notes, ModelScene.Lines(model, ids, Scene3.Blue))) f.ShowDialog();
            }
            catch (Exception ex)
            {
                Kit.Say(null, icon, Title, "Section size stopped", ex.Message, Tone.Bad);
                return 0;
            }
            return 1;
        }

        /// <summary>The selected lines and the lines of the selected members.</summary>
        internal static List<int> SelectedLines(IAxisVMModel model)
        {
            List<int> ids = new List<int>(); Array picked;
            if (model.Lines.SelCount > 0) { model.Lines.GetSelectedItemIds(out picked); Add(ids, picked); }
            if (model.Members.SelCount > 0)
            {
                model.Members.GetSelectedItemIds(out picked);
                if (picked != null)
                    foreach (object m in picked) { Array lines; model.Members.Item[Convert.ToInt32(m)].GetLines(out lines); Add(ids, lines); }
            }
            return ids;
        }
        private static void Add(List<int> ids, Array found)
        {
            if (found == null) return;
            foreach (object o in found) { int id = Convert.ToInt32(o); if (!ids.Contains(id)) ids.Add(id); }
        }

        /// <summary>The section each line has now, and why a line cannot be changed.</summary>
        internal static List<SectionNow> Now(IAxisVMModel model, List<int> ids)
        {
            List<SectionNow> all = new List<SectionNow>();
            foreach (int id in ids)
            {
                SectionNow n = new SectionNow { LineId = id }; all.Add(n);
                try
                {
                    IAxisVMLine line = model.Lines.Item[id]; ELineType type = line.LineType;
                    int material, start = 0, end; RPoint3d a = new RPoint3d(), b = new RPoint3d(); ELineNonLinearity truss; double resistance;
                    if (type == ELineType.ltBeam) line.GetBeamData(out material, out start, out end, ref a, ref b);
                    else if (type == ELineType.ltRib) line.GetRibData(out material, out start, out end, ref a, ref b);
                    else if (type == ELineType.ltTruss) line.GetTrussData(out material, out start, out truss, out resistance);
                    else { n.Problem = "not a beam, rib or truss"; continue; }
                    if (start <= 0) { n.Problem = "has no section"; continue; }
                    IAxisVMCrossSection section = model.CrossSections.Item[start];
                    n.Name = section.Name; n.Width = section.Hy * 1000; n.Depth = section.Hz * 1000;
                    if (section.CrossSectionShape != ECrossSectionShape.cssRectangular) n.Problem = "\"" + section.Name + "\" is not a rectangular section";
                }
                catch (Exception ex) { n.Problem = ex.Message; }
            }
            return all;
        }

        /// <summary>Gives every line its new size. No windows.</summary>
        internal static SectionResult Run(IAxisVMModel model, List<int> ids, SectionChange change)
        {
            SectionResult r = new SectionResult();
            ModelScene.UndoStep(model, "Section size");
            model.BeginUpdate();
            try
            {
                foreach (int id in ids)
                {
                    string reason = Resize(model, id, change);
                    if (reason == null) r.Changed++; else r.Notes.Add("Line " + id + ": " + reason + ".");
                }
            }
            finally
            {
                model.EndUpdate();
                try { model.Refresh(); } catch { }
            }
            return r;
        }

        /// <summary>
        /// Gives one line its new section(s). Returns null when done, otherwise why not.
        /// AxisVM has no "set section": the line is defined again, so everything the definition does not carry is read first and put back.
        /// </summary>
        private static string Resize(IAxisVMModel model, int lineId, SectionChange form)
        {
            try
            {
                IAxisVMLine line = model.Lines.Item[lineId];
                ELineType type = line.LineType;
                int material, start, end;
                RPoint3d startExc = new RPoint3d(), endExc = new RPoint3d();
                ELineNonLinearity trussType = ELineNonLinearity.lnlTensionAndCompression;
                double resistance = 0, kx = 0;
                EAutoExcentricityType auto = EAutoExcentricityType.aetCustom;
                int domain1 = 0, domain2 = 0;

                if (type == ELineType.ltBeam) line.GetBeamData(out material, out start, out end, ref startExc, ref endExc);
                else if (type == ELineType.ltTruss) { line.GetTrussData(out material, out start, out trussType, out resistance); end = start; }
                else if (type == ELineType.ltRib)
                {
                    line.GetRibData(out material, out start, out end, ref startExc, ref endExc);
                    int m, s, e;
                    if (line.GetRibDataWithAutoExcentricity(out m, out s, out e, out auto, out kx, out domain1, out domain2) <= 0) auto = EAutoExcentricityType.aetCustom;
                }
                else return "not a beam, rib or truss";
                if (start <= 0) return "has no section";
                if (end <= 0) end = start;

                string reason;
                int newStart = NewSection(model, start, form, out reason);
                if (newStart <= 0) return reason;
                int newEnd = end == start ? newStart : NewSection(model, end, form, out reason);
                if (newEnd <= 0) return reason;

                int serviceClass = 0, reference = line.Reference;
                double kdef = 0;
                bool timber = type == ELineType.ltBeam ? line.GetTimberBeamData(out material, out serviceClass, out kdef, out start, out end, ref startExc, ref endExc) > 0
                    : type == ELineType.ltTruss ? line.GetTimberTrussData(out material, out serviceClass, out kdef, out start, out trussType, out resistance) > 0
                    : line.GetTimberRibData(out material, out serviceClass, out kdef, out start, out end, ref startExc, ref endExc) > 0;
                RReleases startReleases = new RReleases(), endReleases = new RReleases();
                bool hasReleases = type != ELineType.ltTruss && line.GetStartReleases(ref startReleases) > 0 && line.GetEndReleases(ref endReleases) > 0;
                double[] reductions = new double[Reductions.Length];
                for (int i = 0; i < reductions.Length; i++) reductions[i] = line.get_StiffnessReduction(Reductions[i]);

                int rc;
                if (type == ELineType.ltBeam)
                    rc = timber ? line.DefineAsTimberBeam(material, serviceClass, kdef, newStart, newEnd, ref startExc, ref endExc)
                                : line.DefineAsBeam(material, newStart, newEnd, ref startExc, ref endExc);
                else if (type == ELineType.ltTruss)
                    rc = timber ? line.DefineAsTimberTruss(material, serviceClass, kdef, newStart, trussType, resistance)
                                : line.DefineAsTruss(material, newStart, trussType, resistance);
                else if (auto != EAutoExcentricityType.aetCustom)
                    rc = timber ? line.DefineAsTimberRibWithAutoExcentricity(material, serviceClass, kdef, newStart, newEnd, auto, kx, domain1, domain2)
                                : line.DefineAsRibWithAutoExcentricity(material, newStart, newEnd, auto, kx, domain1, domain2);
                else
                    rc = timber ? line.DefineAsTimberRib(material, serviceClass, kdef, newStart, newEnd, ref startExc, ref endExc)
                                : line.DefineAsRib(material, newStart, newEnd, ref startExc, ref endExc);
                if (rc <= 0) return "AxisVM refused the new section (error " + rc + ")";

                line = model.Lines.Item[lineId];
                if (line.Reference != reference) line.Reference = reference;
                for (int i = 0; i < reductions.Length; i++)
                    if (line.get_StiffnessReduction(Reductions[i]) != reductions[i]) line.set_StiffnessReduction(Reductions[i], reductions[i]);
                if (hasReleases && (line.SetStartReleases(ref startReleases) <= 0 || line.SetEndReleases(ref endReleases) <= 0))
                    return "section changed, but the end releases could not be put back; check them";
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        private static readonly ELineStiffnessReduction[] Reductions = (ELineStiffnessReduction[])Enum.GetValues(typeof(ELineStiffnessReduction));

        /// <summary>The rectangular section with the ticked dimensions replaced; the other dimension is the real one of the section, not read from its name.</summary>
        private static int NewSection(IAxisVMModel model, int sectionId, SectionChange form, out string reason)
        {
            IAxisVMCrossSection current = model.CrossSections.Item[sectionId];
            reason = null;
            if (current.CrossSectionShape != ECrossSectionShape.cssRectangular)
            {
                reason = "\"" + current.Name + "\" is not a rectangular section";
                return 0;
            }
            double width = form.Width.HasValue ? form.Width.Value / 1000.0 : current.Hy;
            double depth = form.Depth.HasValue ? form.Depth.Value / 1000.0 : current.Hz;
            string name = string.Format(CultureInfo.InvariantCulture, "{0:0.##}x{1:0.##}", width * 1000, depth * 1000), free = name;

            // A section with this name may be something else: only reuse one that really has these dimensions.
            for (int n = 2; ; n++)
            {
                int id = model.CrossSections.IndexOf(free);
                if (id <= 0) break;
                IAxisVMCrossSection same = model.CrossSections.Item[id];
                if (same.CrossSectionShape == ECrossSectionShape.cssRectangular && Math.Abs(same.Hy - width) < 1e-6 && Math.Abs(same.Hz - depth) < 1e-6) return id;
                free = name + " (" + n + ")";
            }
            int added = model.CrossSections.AddRectangular(free, width, depth, ECrossSectionProcess.cspOther);
            if (added <= 0) reason = "AxisVM could not add section " + free + " (error " + added + ")";
            return added;
        }
    }
}
