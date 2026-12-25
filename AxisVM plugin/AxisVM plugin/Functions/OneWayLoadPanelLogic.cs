using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;
using System.Windows.Media.Media3D;

namespace AxisVM_plugin.Functions
{
    /// <summary>
    /// Addon "N. One-Way Load Panel": one command for both ways of making one-way load panels.
    ///
    ///   - load panels selected: each panel is rebuilt as one-way panel(s) on the members under its
    ///     outline, and the loads that were on it are carried over;
    ///   - only lines selected: every closed boundary in the selection gets new one-way panel(s).
    ///
    /// The geometry (support / edge-beam classification, edge-strip split) is the shared
    /// <see cref="OneWayPanelBuilder"/>; outlines are resolved onto existing members by
    /// <see cref="PanelBoundaryResolver"/> and loads are carried by <see cref="PanelLoadCarrier"/>.
    /// </summary>
    public class OneWayLoadPanelLogic
    {
        internal sealed class RunStats
        {
            public int Targets, Done, PanelsCreated, LoadsApplied, LoadsLost;
            public readonly List<string> Notes = new List<string>();
            public readonly List<int> PanelUids = new List<int>();
        }

        private const string Title = "One-way panels";

        /// <summary>The command: the window, then the run, then what it did.</summary>
        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("OneWayLoadPanel");
            try
            {
                var model = app.Models.Item[1];
                if (model == null) return -1;

                // A window selection picks a panel together with its edge lines, so selected panels win.
                List<int> panelUids = SelectedPanelUids(model);
                List<ResolvedLine> lines = panelUids.Count > 0 ? new List<ResolvedLine>() : SelectedLines(model);
                if (panelUids.Count == 0 && lines.Count == 0)
                {
                    Kit.Say(null, icon, Title, "Nothing is selected", "Select load panels to turn into one-way panels, or the beams around the bays where you want new ones. Then start this tool again.", Tone.Info);
                    return 0;
                }

                List<List<ResolvedLine>> groups = lines.Count > 0 ? OneWayPanelBuilder.GroupByConnectivity(lines) : new List<List<ResolvedLine>>();
                bool convert = panelUids.Count > 0;
                Scene3 context = new Scene3();
                ModelScene.AddContext(model, context, new HashSet<int>());

                OneWayPanelOptions opt;
                using (OneWayLoadPanelForm form = new OneWayLoadPanelForm(convert, convert ? panelUids.Count : groups.Count,
                    delegate(OneWayPanelOptions o) { return convert ? PreviewPanels(model, panelUids, o, context) : PreviewLines(model, groups, o, context); }))
                {
                    if (form.ShowDialog() != DialogResult.OK) return 1;
                    opt = form.Options;
                }

                RunStats stats = Run(model, panelUids, groups, opt);

                bool good = stats.Done == stats.Targets && stats.LoadsLost == 0;
                List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>(stats.PanelsCreated.ToString(), "one-way panels made"),
                    new KeyValuePair<string, string>(stats.Done + " of " + stats.Targets, convert ? "panels converted" : "bays filled")
                };
                if (convert) facts.Add(new KeyValuePair<string, string>(stats.LoadsApplied.ToString(), "loads moved along"));
                if (stats.LoadsLost > 0) facts.Add(new KeyValuePair<string, string>(stats.LoadsLost.ToString(), "loads lost"));
                using (ResultForm f = new ResultForm(icon, Title, Headline(convert, stats), good ? stats.Notes.Count > 0 ? Tone.Info : Tone.Good : Tone.Warn, facts, stats.Notes, ResultScene(model, stats.PanelUids)))
                    f.ShowDialog();
            }
            catch (Exception ex)
            {
                Kit.Say(null, icon, Title, "One-way panels stopped", ex.Message, Tone.Bad);
                return 0;
            }
            return 1;
        }

        /// <summary>Converts the panels, or makes one in every group of lines. No windows.</summary>
        internal static RunStats Run(IAxisVMModel model, List<int> panelUids, List<List<ResolvedLine>> groups, OneWayPanelOptions opt)
        {
            RunStats stats = new RunStats();
            ModelScene.UndoStep(model, "One-way panels");
            model.BeginUpdate();
            try
            {
                if (panelUids.Count > 0) ConvertPanels(model, panelUids, opt, stats);
                else CreateFromLines(model, groups, opt, stats);
            }
            finally
            {
                model.EndUpdate();
                try { model.Refresh(); } catch { }
            }
            return stats;
        }

        private static Scene3 From(Scene3 context, HashSet<int> except)
        {
            Scene3 s = new Scene3();
            foreach (Bar3 b in context.Bars) if (!except.Contains(b.Id)) s.Bars.Add(b);
            s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Blue, "receives load"));
            s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Red, "span"));
            return s;
        }

        internal static OneWayPreview PreviewLines(IAxisVMModel model, List<List<ResolvedLine>> groups, OneWayPanelOptions opt, Scene3 context)
        {
            HashSet<int> used = new HashSet<int>();
            foreach (List<ResolvedLine> g in groups) foreach (ResolvedLine l in g) used.Add(l.LineId);
            OneWayPreview p = new OneWayPreview { Scene = From(context, used) };
            for (int i = 0; i < groups.Count; i++)
            {
                OneWayPanelBuilder.SpanPreview s = OneWayPanelBuilder.Preview(model, groups[i], opt);
                if (s.Problem != null) p.Problems.Add("Bay " + (i + 1) + " cannot be used: " + s.Problem + ".");
                HashSet<int> supports = new HashSet<int>(s.Supports);
                foreach (ResolvedLine l in groups[i])
                {
                    Bar3 b = ModelScene.Bar(model, l.LineId, true);
                    if (b != null) { b.Colour = supports.Contains(l.LineId) ? Scene3.Blue : Scene3.Quiet; p.Scene.Bars.Add(b); }
                }
                AddBay(p.Scene, s, i + 1);
            }
            return p;
        }

        internal static OneWayPreview PreviewPanels(IAxisVMModel model, List<int> uids, OneWayPanelOptions opt, Scene3 context)
        {
            HashSet<int> used = new HashSet<int>(); OneWayPreview p = new OneWayPreview();
            List<OneWayPanelBuilder.SpanPreview> all = new List<OneWayPanelBuilder.SpanPreview>();
            for (int i = 0; i < uids.Count; i++)
            {
                // The run looks for members along the outline; for the picture the contour lines are enough.
                List<ResolvedLine> segments = new List<ResolvedLine>();
                Array ids = null;
                int index = model.LoadPanels.get_IndexOfUID(uids[i]);
                if (index > 0 && model.LoadPanels.Item[index].GetContourLineIDs(ref ids) > 0 && ids != null)
                    foreach (object o in ids) segments.Add(OneWayPanelBuilder.ResolveLine(model, Math.Abs(Convert.ToInt32(o))));
                if (segments.Count < 3) { all.Add(null); continue; } // a drawn polygon: only the run can find its members
                OneWayPanelBuilder.SpanPreview s = OneWayPanelBuilder.Preview(model, segments, opt);
                if (s.Problem != null) p.Problems.Add("Panel " + (i + 1) + " cannot be used: " + s.Problem + ".");
                all.Add(s);
                foreach (ResolvedLine l in segments) used.Add(l.LineId);
            }
            p.Scene = From(context, used);
            Dictionary<int, bool> receives = new Dictionary<int, bool>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null) continue;
                foreach (int id in all[i].Beams) if (!receives.ContainsKey(id)) receives[id] = false;
                foreach (int id in all[i].Supports) receives[id] = true;
                AddBay(p.Scene, all[i], i + 1);
            }
            foreach (KeyValuePair<int, bool> kv in receives)
            {
                Bar3 b = ModelScene.Bar(model, kv.Key, true);
                if (b != null) { b.Colour = kv.Value ? Scene3.Blue : Scene3.Quiet; p.Scene.Bars.Add(b); }
            }
            return p;
        }

        private static void AddBay(Scene3 scene, OneWayPanelBuilder.SpanPreview s, int number)
        {
            if (s.Outline == null) return;
            Plate3 plate = new Plate3 { Id = number, Colour = s.Problem == null ? Scene3.Blue : Scene3.Orange, Alpha = 45 };
            foreach (RNode n in s.Outline) plate.Outline.Add(new Point3D(n.x, n.y, n.z));
            scene.Plates.Add(plate);
            if (s.Span == null || s.Centre == null) return;
            scene.Arrows.Add(new Arrow3 { At = new Point3D(s.Centre[0], s.Centre[1], s.Centre[2]), Direction = new Vector3D(s.Span[0], s.Span[1], s.Span[2]), Metres = s.Length * 0.62, Both = true, Colour = Scene3.Red });
        }

        /// <summary>The new panels as AxisVM has them now, with the members it lists as receiving their load.</summary>
        private static Scene3 ResultScene(IAxisVMModel model, List<int> uids)
        {
            HashSet<int> receiving = new HashSet<int>();
            foreach (int uid in uids)
            {
                Array arr = null; int index = model.LoadPanels.get_IndexOfUID(uid);
                try { if (index > 0) model.LoadPanels.Item[index].GetLines(out arr); } catch { }
                if (arr != null) foreach (object o in arr) { int id = Convert.ToInt32(o); if (id > 0) receiving.Add(id); }
            }
            Scene3 s = ModelScene.Lines(model, receiving, Scene3.Blue);
            foreach (int uid in uids) { Plate3 p = ModelScene.Panel(model, uid); if (p != null) s.Plates.Add(p); }
            s.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Blue, "receives load"));
            return s;
        }

        // ==================================================================
        // Lines -> new panels
        // ==================================================================

        private static void CreateFromLines(IAxisVMModel model, List<List<ResolvedLine>> groups, OneWayPanelOptions opt, RunStats stats)
        {
            // Splitting for edge strips renumbers lines: remember each group by UID.
            List<List<int>> groupUids = new List<List<int>>();
            foreach (List<ResolvedLine> group in groups)
            {
                List<int> uids = new List<int>(group.Count);
                foreach (ResolvedLine line in group) uids.Add(model.Lines.get_UID(line.LineId));
                groupUids.Add(uids);
            }
            stats.Targets = groups.Count;

            for (int g = 0; g < groupUids.Count; g++)
            {
                string label = "Boundary " + (g + 1);
                List<ResolvedLine> current = new List<ResolvedLine>(groupUids[g].Count);
                foreach (int uid in groupUids[g])
                {
                    int lineId = model.Lines.get_IndexOfUID(uid);
                    if (lineId > 0) current.Add(OneWayPanelBuilder.ResolveLine(model, lineId));
                }
                if (current.Count != groupUids[g].Count)
                {
                    stats.Notes.Add(label + ": skipped, some of its lines no longer exist.");
                    continue;
                }

                List<int> made = OneWayPanelBuilder.GeneratePanels(model, current, opt, g + 1, stats.Notes);
                if (made.Count == 0) continue;

                stats.Done++;
                stats.PanelsCreated += made.Count; stats.PanelUids.AddRange(made);
                CheckReceivers(model, made, label, stats.Notes);
            }
        }

        // ==================================================================
        // Load panels -> one-way panels
        // ==================================================================

        private static void ConvertPanels(IAxisVMModel model, List<int> panelUids, OneWayPanelOptions opt, RunStats stats)
        {
            stats.Targets = panelUids.Count;
            for (int p = 0; p < panelUids.Count; p++)
            {
                string label = "Panel " + (p + 1);
                try { ConvertPanel(model, panelUids[p], p + 1, label, opt, stats); }
                catch (Exception ex) { stats.Notes.Add(string.Format("{0}: FAILED ({1}).", label, ex.Message)); }
            }
        }

        private static void ConvertPanel(IAxisVMModel model, int panelUid, int number, string label, OneWayPanelOptions opt, RunStats stats)
        {
            int idx = model.LoadPanels.get_IndexOfUID(panelUid);
            if (idx <= 0) { stats.Notes.Add(label + ": no longer exists."); return; }

            // 1. Outline -> boundary lines on the existing members.
            PanelBoundaryResolver.Result outline;
            string err;
            if (!PanelBoundaryResolver.TryResolve(model, idx, out outline, out err))
            {
                stats.Notes.Add(string.Format("{0}: skipped, {1}. The panel was left unchanged.", label, err));
                return;
            }

            string invalid = OneWayPanelBuilder.ValidateBoundary(model, outline.Segments, opt);
            if (invalid != null)
            {
                PanelBoundaryResolver.DeleteCreatedLines(model, outline);
                stats.Notes.Add(string.Format("{0}: skipped, {1}. The panel was left unchanged.", label, invalid));
                return;
            }

            if (outline.ReplacedLines > 0)
                stats.Notes.Add(string.Format("{0}: {1} plain line(s) on its outline duplicate members - the members are used. " +
                    "Delete the duplicates if they are left over from an earlier run.", label, outline.ReplacedLines));
            if (outline.CreatedLineUids.Count > 0)
                stats.Notes.Add(string.Format("{0}: no line existed along part of its outline - {1} plain line(s) were added there.",
                    label, outline.CreatedLineUids.Count));

            // 2. Take the loads off the panel. They are deleted first, explicitly, so none are
            //    orphaned by the panel deletion and none are applied twice.
            PanelLoadCarrier.Captured captured = PanelLoadCarrier.Capture(model, idx);
            if (captured.NotCarried > 0)
                stats.Notes.Add(string.Format("{0}: {1} load(s) of another kind (line/polyline) are on it and are NOT carried over.",
                    label, captured.NotCarried));
            PanelLoadCarrier.DeleteCaptured(model, captured);

            idx = model.LoadPanels.get_IndexOfUID(panelUid);
            if (idx <= 0 || model.LoadPanels.Delete(idx) <= 0)
            {
                PanelBoundaryResolver.DeleteCreatedLines(model, outline);
                int back = PanelLoadCarrier.Reapply(model, captured.Loads, new List<int> { panelUid }, label, stats.Notes);
                stats.LoadsLost += captured.Loads.Count - back;
                stats.Notes.Add(label + ": AxisVM refused to delete the original panel - it was left as it was.");
                return;
            }

            // 3. Rebuild as one-way.
            List<int> boundaryUids = new List<int>(outline.Segments.Count);
            foreach (ResolvedLine s in outline.Segments) boundaryUids.Add(model.Lines.get_UID(s.LineId));

            List<int> made;
            try { made = OneWayPanelBuilder.GeneratePanels(model, outline.Segments, opt, number, stats.Notes, boundaryUids); }
            catch (Exception ex)
            {
                stats.Notes.Add(string.Format("{0}: one-way generation failed ({1}).", label, ex.Message));
                made = new List<int>();
            }

            if (made.Count > 0)
            {
                stats.Done++;
                stats.PanelsCreated += made.Count; stats.PanelUids.AddRange(made);
                CheckReceivers(model, made, label, stats.Notes);
            }
            else
            {
                // Never leave a hole: put a plain (two-way) panel back and keep its loads.
                int restored = RestorePlainPanel(model, boundaryUids);
                if (restored <= 0)
                {
                    stats.Notes.Add(string.Format("{0}: FAILED and the original panel could not be restored - {1} load(s) were lost.",
                        label, captured.Loads.Count));
                    stats.LoadsLost += captured.Loads.Count;
                    return;
                }
                made.Add(model.LoadPanels.get_UID(restored));
                stats.Notes.Add(label + ": could not be made one-way - a plain load panel was put back with its loads.");
            }

            // 4. Loads back on.
            int applied = PanelLoadCarrier.Reapply(model, captured.Loads, made, label, stats.Notes);
            stats.LoadsApplied += applied;
            stats.LoadsLost += captured.Loads.Count - applied;
        }

        private static int RestorePlainPanel(IAxisVMModel model, List<int> boundaryUids)
        {
            List<int> ids = new List<int>();
            foreach (int uid in boundaryUids)
            {
                int id = model.Lines.get_IndexOfUID(uid);
                if (id > 0) ids.Add(id);
            }
            if (ids.Count < 3) return 0;

            Array arr = Array.CreateInstance(typeof(int), new int[] { ids.Count }, new int[] { 1 });
            for (int i = 0; i < ids.Count; i++) arr.SetValue(ids[i], i + 1);
            int pid;
            try { pid = model.LoadPanels.AddFromLineIDs(ref arr); } catch { return 0; }
            if (pid > 0) { try { model.LoadPanels.Item[pid].Auto = ELongBoolean.lbTrue; } catch { } }
            return pid;
        }

        // ==================================================================
        // Checks and selection
        // ==================================================================

        /// <summary>
        /// Warns when a new panel sends load to a line without a beam / rib / truss: AxisVM drops
        /// that load at analysis, so it would silently vanish from the results.
        /// </summary>
        private static void CheckReceivers(IAxisVMModel model, List<int> panelUids, string label, List<string> notes)
        {
            HashSet<int> plain = new HashSet<int>();
            foreach (int uid in panelUids)
            {
                int pidx = model.LoadPanels.get_IndexOfUID(uid);
                if (pidx <= 0) continue;
                Array arr = null;
                try { model.LoadPanels.Item[pidx].GetLines(out arr); } catch { continue; }
                if (arr == null) continue;
                foreach (object o in arr)
                {
                    int id = Convert.ToInt32(o);
                    if (id <= 0) continue;
                    ELineType type;
                    try { type = model.Lines.Item[id].LineType; } catch { continue; }
                    if (type == ELineType.ltSimpleLine) plain.Add(id);
                }
            }
            if (plain.Count > 0)
                notes.Add(string.Format("{0}: WARNING - {1} receiving line(s) have no beam/rib element (line {2}). " +
                    "Load sent to them does not reach the structure; define them as beams or ribs.",
                    label, plain.Count, string.Join(", ", plain)));
        }

        /// <summary>Load panels have no GetSelectedItemIds; the selection is read index by index.</summary>
        internal static List<int> SelectedPanelUids(IAxisVMModel model)
        {
            List<int> uids = new List<int>();
            if (model.LoadPanels == null) return uids;

            int count = 0;
            try { count = model.LoadPanels.Count; } catch { return uids; }

            for (int i = 1; i <= count; i++)
            {
                try
                {
                    if (model.LoadPanels.get_Selected(i) == ELongBoolean.lbTrue) uids.Add(model.LoadPanels.get_UID(i));
                }
                catch { }
            }
            return uids;
        }

        /// <summary>
        /// The selected lines. Where a plain line lies on the same two nodes as a member (a duplicate,
        /// often left by an earlier run), only the member is kept, otherwise the boundary would branch.
        /// </summary>
        private static List<ResolvedLine> SelectedLines(IAxisVMModel model)
        {
            Array selected = null;
            try { model.Lines.GetSelectedItemIds(out selected); } catch { }
            return Resolve(model, selected);
        }

        /// <summary>The given lines as panel edges (line numbers).</summary>
        internal static List<ResolvedLine> Resolve(IAxisVMModel model, System.Collections.IEnumerable selected)
        {
            List<ResolvedLine> result = new List<ResolvedLine>();
            if (selected == null) return result;

            Dictionary<long, int> byNodes = new Dictionary<long, int>(); // node pair -> position in result
            foreach (object o in selected)
            {
                int id = Convert.ToInt32(o);
                if (id <= 0) continue;
                ResolvedLine line = OneWayPanelBuilder.ResolveLine(model, id);
                long key = (long)Math.Min(line.NodeId1, line.NodeId2) << 32 | (uint)Math.Max(line.NodeId1, line.NodeId2);

                int at;
                if (!byNodes.TryGetValue(key, out at))
                {
                    byNodes[key] = result.Count;
                    result.Add(line);
                }
                else if (IsPlain(model, result[at].LineId) && !IsPlain(model, id))
                {
                    result[at] = line;
                }
            }
            return result;
        }

        private static bool IsPlain(IAxisVMModel model, int lineId)
        {
            try { return model.Lines.Item[lineId].LineType == ELineType.ltSimpleLine; } catch { return false; }
        }

        private static string Headline(bool convert, RunStats s)
        {
            string head = s.PanelsCreated == 0 ? "No one-way panel was made."
                : convert ? "Turned " + Kit.Count(s.Done, "load panel", "load panels") + " into " + Kit.Count(s.PanelsCreated, "one-way panel", "one-way panels") + "."
                : "Made " + Kit.Count(s.PanelsCreated, "one-way panel", "one-way panels") + " in " + Kit.Count(s.Done, "bay", "bays") + ".";
            if (s.LoadsLost > 0) head += " " + Kit.Count(s.LoadsLost, "load was", "loads were") + " lost; see the notes.";
            return head;
        }
    }
}
