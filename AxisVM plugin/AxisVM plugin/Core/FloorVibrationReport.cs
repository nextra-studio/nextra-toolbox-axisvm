using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The report of "Floor vibration": masses, modes of the model, the way to v_rms and a_rms at one point, and the limits of the wanted level.</summary>
    internal static class FloorVibrationReport
    {
        private static string N(double v, string f = "0.###") { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        private static string Name(int level) { return level < 0 ? "not rated" : level < 8 ? TimberSlsMath.Levels[level] : "none"; }
        private static Bitmap Plot(WalkCurve c) { using (WalkPlot p = new WalkPlot(178) { Size = new Size(900, 260), Curve = c }) return ReportPaper.Shot(p); }

        /// <param name="target">wanted level, 0 = I</param>
        /// <param name="here">place of the point in the list of the floor</param>
        /// <param name="pushed">the places with 1 kN, softest first; empty: not calculated</param>
        public static ReportPaper Build(FloorModel m, ModeSet s, FloorLevel level, WalkInput w, FloorRating q, int target, bool homes, int here, IList<LoadSpot> pushed, IEnumerable<string> notes, Bitmap scene)
        {
            ReportPaper p = new ReportPaper("Floor vibration", "Walking on the floor, " + (w.Simple ? "EN 1995-1-1:2025, 9.3.2, on the modes of the model" : "EN 1995-1-1:2025, Annex E.3, with the modes of the model"), m.Path); TimberSlsMath.Table91 lim = new TimberSlsMath.Table91(); WalkResult r = q.At[here]; List<int> which = q.Near(level, here, s.TotalMass); List<FloorMode> modes = which.Select(i => q.Modes[i]).ToList(); if (modes.Count == 0) throw new InvalidOperationException("No calculated mode moves this point, so there is nothing to report for it. Choose the worst point."); double f1 = modes.Min(x => x.F), free = 4 * w.Fw; if (homes || target <= 1) free = Math.Max(free, 8);
            bool resonant = f1 < free, stiff = w.Simple; double least = target <= lim.LastFixedFrequency ? lim.F1Min : free; int reached = q.Level.Max(); if (stiff && pushed.Count > 0) reached = Math.Max(reached, FloorModes.Stiff(pushed[0].Mm, w.Span)); var at = m.Points[level.Points[here]]; string place = "node " + (level.Points[here] + 1) + " (x " + N(at.X, "0.##") + ", y " + N(at.Y, "0.##") + ", z " + N(at.Z, "0.##") + " m)";
            p.Chapter("Summary"); if (scene != null) p.Picture(scene, "The floor"); p.Facts("Floor", level.ToString(), "Level reached by the whole floor", Name(reached) + (stiff && pushed.Count == 0 ? " (without the limit for 1 kN)" : ""), "Level wanted", Name(target) + ", Table 9.1", "Point shown below", place); p.Notes(notes);
            p.Check("Frequency", "9.3.3, Table 9.1", least, f1, "Hz", "The lowest frequency has to be at least this high."); p.Check("Velocity v_rms", "Table 9.1", r.V * 1000, lim.VRmsLim[target] * 1000, "mm/s");
            if (resonant) p.Check("Acceleration a_rms", "Table 9.1", r.A, lim.ARmsLim[target], "m/s²", double.IsNaN(lim.ARmsLim[target]) ? "This level does not allow resonance." : ""); else p.Text("The floor is too high in frequency for resonance (" + N(f1, "0.0") + " Hz, limit " + N(free, "0.0") + " Hz): the acceleration needs no check.");
            if (pushed.Count > 0) { double most = lim.WLim(target, w.Span); if (stiff) p.Check("Deflection under 1 kN", "(9.17), Table 9.1", pushed[0].Mm, most, "mm", "At " + pushed[0].Name.ToLowerInvariant() + ", the place that gives way most."); else p.Text("Largest deflection under 1 kN: " + N(pushed[0].Mm) + " mm, " + pushed[0].Name.ToLowerInvariant() + ". Annex E.3 has no limit for it."); } else if (stiff) p.Check("Deflection under 1 kN", "Table 9.1", 0, double.NaN, "mm", "Not calculated yet.");

            p.Chapter("Masses and modes"); if (s.Weighed != null) p.Table(new[] { "Load case", "Kind", "Counts" }, s.Weighed, "llr"); else if (s.Name.Contains(FloorVibrationFunction.MassName)) p.Text("These modes were in the model already: the shares of the load cases are those that the combination had when they were calculated."); p.Facts("Masses from", s.Name, "Mass of the whole model", N(s.TotalMass, "0") + " kg", "Calculated with", "AxisVM: supports, hinges, columns and beams as in the model");
            p.Table(new[] { "Mode", "$f_n", "$M_n", "$mu_n", "Of all mass" }, which.Select((i, k) => { double top = Top(modes[k]); return new[] { q.Numbers[i].ToString(), N(modes[k].F, "0.000") + " Hz", N(modes[k].Mass / top / top, "0") + " kg", N(Math.Abs(modes[k].Shape[here]) / top), N(100 * modes[k].Mass / top / top / s.TotalMass, "0.0") + " %" }; }), "lrrrr"); p.Text("M_n: modal mass with the largest movement of the floor taken as 1. μ_n: movement of the point in that mode. Walker and receiver stand at the same point.");

            p.Chapter("The point, " + place); p.Facts("$zeta", N(100 * w.Zeta) + " %", "$f_w", N(w.Fw) + " Hz", "$l", N(w.Span) + " m", "Steps", w.Simple ? "a sine of 0.4 x 50 N at f_1; the walker has 70 kg" : "700 N, 0.7 m long"); FloorMode a = modes.OrderBy(x => x.F).First(); double n = Top(a), mass = a.Mass / n / n, mu = Math.Abs(a.Shape[here]) / n; p.Section("Velocity after one step");
            if (w.Simple) { double push = p.Step("I_mod = k_red*42*f_w^1.43/f_1^1.3", "Ns", "(9.21)", FloorWalk.Impulse(f1, w.Fw), "k_red", FloorWalk.Reduced, "f_w", w.Fw, "f_1", f1); p.Step("v_1 = 1000*I_mod*mu_1^2/(M_1 + 70*mu_1^2)", "mm/s", "first mode", double.NaN, "I_mod", push, "mu_1", mu, "M_1", mass); p.Text("The other modes up to 25 Hz follow in the same way. v(t) = Σ v_n e^(-2π ζ f_n t) cos(2π f_n t), and v_rms is its root mean square over one step, 1/f_w."); }
            else { double push = p.Step("I_mod.1 = 54*f_w^1.43/f_1^1.3", "Ns", "(E.3)", double.NaN, "f_w", w.Fw, "f_1", f1); p.Step("v_1 = 1000*I_mod.1*mu_1^2/M_1", "mm/s", "first mode", double.NaN, "I_mod.1", push, "mu_1", mu, "M_1", mass); p.Text("The other modes up to 2 f_1, at most 25 Hz, follow in the same way. v(t) = Σ v_n e^(-2π ζ f_n t) sin(2π f_n t), and v_rms is its root mean square over one step, 1/f_w."); }
            p.Picture(Plot(FloorWalk.Step(modes, here, w)), "Velocity at the point after one step"); double weight = f1 < 8 ? 5e-3 / (2 * Math.PI * f1) : 1e-4; p.Step("R_v = v_rms/v_base", "", f1 < 8 ? "base 0.005/(2π f_1) below 8 Hz" : "base 0.1 mm/s", r.Rv, "v_rms", r.V * 1000, "v_base", weight * 1000);
            if (r.A > 0)
            {
                p.Section("Acceleration while walking"); if (w.Simple) { double top = FloorWalk.Sine(modes, here, w, f1); p.Text("The sine at the lowest frequency, all modes up to 25 Hz with their phase, gives the amplitude a_max."); p.Step("a_rms = a_max/sqrt(2)", "m/s²", "9.3.2", r.A, "a_max", top); }
                else
                {
                    double[] R = FloorModes.Harmonics(modes, here, w, r.AtFw); p.Table(new[] { "Harmonic", "Frequency", "Part of the weight", "Built up to", "R" }, Enumerable.Range(1, 4).Select(h => new[] { h.ToString(), N(h * r.AtFw) + " Hz", N(FloorModes.Load(h, h * r.AtFw)), N(100 * (1 - Math.Exp(-2 * Math.PI * w.Zeta * 0.55 * h * w.Span / w.Stride)), "0.0") + " %", N(R[h - 1]) }), "lrrrr"); p.Text("Walking at " + N(r.AtFw) + " Hz, the worst of 1.5, 2.0 and 2.5 Hz up to that of this floor. Every harmonic acts on all modes up to 15 Hz, with their phase, (E.7) to (E.18).");
                    double all = p.Step("R_a = sqrt(R_1^2 + R_2^2 + R_3^2 + R_4^2)", "", "(E.19)", r.Ra, "R_1", R[0], "R_2", R[1], "R_3", R[2], "R_4", R[3]); p.Step("a_rms = 0.005*R_a", "m/s²", "(E.20)", r.A, "R_a", all); p.Picture(Plot(FloorWalk.Resonance(modes, here, w)), "Acceleration by walking frequency");
                }
                p.Picture(Plot(FloorWalk.Walk(modes, here, w, r.AtFw)), "Acceleration at the point while somebody walks");
            }
            if (pushed.Count > 0) { p.Chapter("Deflection under 1 kN"); Stiffness(p, m, s, level, w, q, target, homes, pushed, pushed[0]); }
            p.Chapter("Worst points"); p.Table(new[] { "Node", "x, y, z", "Velocity", "Acceleration", "Level" }, Enumerable.Range(0, q.At.Length).OrderByDescending(i => q.Level[i]).ThenByDescending(i => q.At[i].V).Take(15).Select(i => { var x = m.Points[level.Points[i]]; return new[] { (level.Points[i] + 1).ToString(), N(x.X, "0.##") + ", " + N(x.Y, "0.##") + ", " + N(x.Z, "0.##") + " m", N(q.At[i].V * 1000) + " mm/s", N(q.At[i].A, "0.0000") + " m/s²", Name(q.Level[i]) }; }), "llrrl"); return p;
        }
        internal static string Carried(LoadSpot x) { return x.Nodes.Length == 1 ? "node " + (x.Nodes[0] + 1) : string.Join(" + ", x.Nodes.Select((n, i) => N(100 * x.Share[i], "0") + " % node " + (n + 1))); }

        /// <summary>All places with 1 kN, and the way to the value of one of them.</summary>
        private static void Stiffness(ReportPaper p, FloorModel m, ModeSet s, FloorLevel level, WalkInput w, FloorRating q, int target, bool homes, IList<LoadSpot> all, LoadSpot x)
        {
            p.Table(new[] { "1 kN at", "x, y", "Goes to", "$w_1kN", "Velocity", "Level" }, all.Select(o => { double f; int k; WalkResult r = m.Walk(s, level, q, o, w, homes, out f, out k); return new[] { o.Name, N(o.X, "0.##") + ", " + N(o.Y, "0.##") + " m", Carried(o), N(o.Mm) + " mm", N(r.V * 1000) + " mm/s", Name(k) }; }), "lllrrl");
            p.Note("The supports, main beams, columns and hinges of the model give way too: their movement is in these values. No creep."); p.Section(x.Name); Way(p, w, target, x);
        }
        private static void Way(ReportPaper p, WalkInput w, int target, LoadSpot x)
        {
            if (x.Kind == SpotKind.Panel) p.Text(x.Nodes.Length == 2 ? "The panel has no stiffness in the model. Its 1 kN goes to the two beams that face each other with the shortest way between them, by the lever rule, and the beams move." : "The panel has no stiffness in the model. Its 1 kN goes to one beam.");
            if (x.Nodes.Length == 2) { p.Facts("On node " + (x.Nodes[0] + 1), N(x.Share[0]) + " kN, it goes down " + N(x.NodeMm[0]) + " mm", "On node " + (x.Nodes[1] + 1), N(x.Share[1]) + " kN, it goes down " + N(x.NodeMm[1]) + " mm"); p.Step("w_1kN = r_1*w_1 + r_2*w_2", "mm", "", x.Mm, "r_1", x.Share[0], "w_1", x.NodeMm[0], "r_2", x.Share[1], "w_2", x.NodeMm[1]); p.Note("The bending of the board or panel between the beams is not in the model, so it is not in this value: add it." + (x.Most ? " How the two beams move each other was not found, so the most that is possible is taken." : "")); }
            else p.Text("w_1kN = Σ φ_n² / (M_n ω_n²) over all modes of an analysis with this load as mass. That is the static deflection of the model at node " + (x.Nodes[0] + 1) + ", without creep.");
            double most = new TimberSlsMath.Table91().WLim(target, w.Span); if (w.Simple) p.Check("Deflection under 1 kN", "(9.17), Table 9.1", x.Mm, most, "mm"); else p.Text("For level " + Name(target) + " the method of 9.3.2 allows " + N(most) + " mm. Annex E.3, chosen here, has no limit for it.");
        }
        /// <summary>One place with 1 kN, for the window: how the load goes to the beams, and walking there.</summary>
        internal static ReportPaper Place(FloorModel m, ModeSet s, FloorLevel level, WalkInput w, FloorRating q, int target, bool homes, LoadSpot x)
        {
            ReportPaper p = new ReportPaper("Floor vibration", "", m.Path); TimberSlsMath.Table91 lim = new TimberSlsMath.Table91(); double f; int k; WalkResult r = m.Walk(s, level, q, x, w, homes, out f, out k); p.Section(x.Name + ", 1 kN"); Way(p, w, target, x);
            p.Section("Walking at this place"); if (k < 0) { p.Text("No calculated mode moves it."); return p; } p.Facts("Lowest frequency", N(f, "0.0") + " Hz", "Level", Name(k)); p.Check("Velocity v_rms", "Table 9.1", r.V * 1000, lim.VRmsLim[target] * 1000, "mm/s"); if (r.A > 0) p.Check("Acceleration a_rms", "Table 9.1", r.A, lim.ARmsLim[target], "m/s²", double.IsNaN(lim.ARmsLim[target]) ? "This level does not allow resonance." : ""); return p;
        }
        private static double Top(FloorMode x) { return x.Shape.Max(v => Math.Abs(v)); }
    }
}
