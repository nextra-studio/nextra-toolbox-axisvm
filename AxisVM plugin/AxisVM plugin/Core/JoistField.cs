using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>What a beam is for the vibration check of a floor.</summary>
    public enum FloorRole
    {
        [Description("Automatic")] Auto,
        /// <summary>One of many beams side by side: the floor of the room is checked.</summary>
        [Description("Joist floor")] Joist,
        /// <summary>A beam by itself with the strip of floor it carries: own frequency and deflection under 1 kN.</summary>
        [Description("Beam, no joists")] Beam,
        [Description("Not a floor")] None
    }

    /// <summary>A level beam or rib of the model, ends in m; Slabs: the domains it lies on.</summary>
    public sealed class FieldLine { public double[] A, B; public int[] Slabs = new int[0]; }

    /// <summary>The floor that belongs to one beam: what is beside it, and what the check takes.</summary>
    public sealed class FloorField
    {
        /// <summary>Never Auto after the search.</summary>
        public FloorRole Role = FloorRole.None; public string Why = "";
        /// <summary>From the middle of the beam to the closest parallel beam on each side, m; NaN: none.</summary>
        public double Left = double.NaN, Right = double.NaN;
        /// <summary>One side found: that distance. Both: their average.</summary>
        public double Strip = double.NaN;
        /// <summary>Width over all joists that stand side by side with this one, m.</summary>
        public double Run = double.NaN;
        /// <summary>What the check uses, m; NaN: not known. Spacing only for joists.</summary>
        public double Width = double.NaN, Spacing = double.NaN; public string WidthFrom = "", SpacingFrom = "";
        /// <summary>Stiffness across the beams, Nm²/m.</summary>
        public double Across = double.NaN; public string AcrossFrom = "";
        /// <summary>The beams beside it stand as close as joists do. The average alone does not tell: 2.10 m to one side and 0.17 m to the next module is no joist.</summary>
        public bool Close { get { return Math.Max(double.IsNaN(Left) ? 0 : Left, double.IsNaN(Right) ? 0 : Right) <= JoistField.MostSpacing && Strip > 0; } }
        /// <summary>The floor that one beam carries: its spacing, or the whole width without joists.</summary>
        public double Each { get { return Role == FloorRole.Joist ? Spacing : Width; } }
    }

    /// <summary>Finds joists and floor widths from the geometry of the model. Pure arithmetic.</summary>
    public static class JoistField
    {
        /// <summary>Beams further apart than this are no joists by themselves, m.</summary>
        public const double MostSpacing = 1.25;
        /// <summary>Two beams closer than this are a pair, not neighbours, m.</summary>
        public const double Pair = 0.12;
        /// <summary>Beams of one floor lie at the same height within this, m.</summary>
        public const double SameLevel = 0.12;

        private static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        private static double[] Minus(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }

        /// <summary>
        /// Looks sideways from the middle of the beam a-b, level and square to it, and measures to every parallel beam at the same height.
        /// </summary>
        public static FloorField Look(double[] a, double[] b, int[] slabs, IList<FieldLine> lines)
        {
            FloorField f = new FloorField(); double[] t = Minus(b, a); double l = Math.Sqrt(Dot(t, t)); if (l < 1e-9) return f; for (int i = 0; i < 3; i++) t[i] /= l;
            double[] n = { -t[1], t[0], 0 }; double w = Math.Sqrt(Dot(n, n)); if (w < 0.17) return f; n[0] /= w; n[1] /= w;   // upright: no side to look to
            double[] mid = { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 }; List<KeyValuePair<double, FieldLine>> hits = new List<KeyValuePair<double, FieldLine>>();
            foreach (FieldLine q in lines)
            {
                double[] pa = Minus(q.A, mid), pb = Minus(q.B, mid); double sa = Dot(pa, t), sb = Dot(pb, t), long2 = Dot(Minus(q.B, q.A), Minus(q.B, q.A));
                if (Math.Min(sa, sb) > 0.02 || Math.Max(sa, sb) < -0.02 || long2 < 1e-8 || (sb - sa) * (sb - sa) < 0.992 * long2) continue;   // does not pass the middle, or not parallel within 5 degrees
                double u = Math.Max(0, Math.Min(1, -sa / (sb - sa))); double off = pa[0] * n[0] + pa[1] * n[1] + u * ((pb[0] - pa[0]) * n[0] + (pb[1] - pa[1]) * n[1]), z = pa[2] + u * (pb[2] - pa[2]);
                if (Math.Abs(z) <= SameLevel && Math.Abs(off) > 0.02) hits.Add(new KeyValuePair<double, FieldLine>(off, q));
            }
            double run = 0;
            foreach (int side in new[] { 1, -1 })
            {
                double at = 0, first = double.NaN; bool on = true;
                foreach (KeyValuePair<double, FieldLine> h in hits.Where(h => h.Key * side > 0).OrderBy(h => h.Key * side))
                {
                    double d = h.Key * side; if (d - at < 0.02) continue; if (double.IsNaN(first) && d >= Pair) first = d;
                    // the row of joists ends at the first wide gap and where another floor begins
                    if (on && (d - at > MostSpacing || slabs.Length > 0 && h.Value.Slabs.Length > 0 && !slabs.Intersect(h.Value.Slabs).Any())) on = false; if (on) { run += d - at; at = d; } else if (!double.IsNaN(first)) break;
                    if (!on) at = d;
                }
                if (side == 1) f.Left = first; else f.Right = first;
            }
            f.Strip = double.IsNaN(f.Left) ? f.Right : double.IsNaN(f.Right) ? f.Left : (f.Left + f.Right) / 2; f.Run = run > 0 ? run : double.NaN; return f;
        }

        /// <summary>
        /// Joist or beam: close neighbours make a joist, unless other beams end on it. carries: beams longer than a blocking piece that this one holds between its ends.
        /// </summary>
        public static void Decide(FloorField f, double length, int carries)
        {
            if (length < 0.3) { f.Role = FloorRole.None; f.Why = "short piece"; return; }
            if (carries > 0) { f.Role = FloorRole.Beam; f.Why = carries == 1 ? "a beam ends on it" : carries + " beams end on it"; return; }
            if (f.Close) { if (length < MostSpacing) { f.Role = FloorRole.None; f.Why = "short piece between joists"; return; } f.Role = FloorRole.Joist; f.Why = "beams at " + Sides(f); return; }
            f.Role = FloorRole.Beam; f.Why = double.IsNaN(f.Strip) ? "no parallel beam beside it" : "beams at " + Sides(f);
        }
        /// <summary>The distances to both sides in words.</summary>
        public static string Sides(FloorField f) { Func<double, string> n = x => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); return double.IsNaN(f.Left) ? double.IsNaN(f.Right) ? "-" : n(f.Right) + " m, one side" : double.IsNaN(f.Right) ? n(f.Left) + " m, one side" : n(f.Left) + " and " + n(f.Right) + " m"; }

        /// <summary>Width and spacing of the check: typed values first, then what was found.</summary>
        public static void Take(FloorField f, FloorRole role, double width, double spacing, double usualSpacing)
        {
            if (role != FloorRole.Auto && role != f.Role) { f.Role = role; f.Why = "chosen"; }
            bool own = !double.IsNaN(width) && width > 0, set = !double.IsNaN(spacing) && spacing > 0, rows = f.Close;
            f.Width = own ? width : f.Role == FloorRole.Joist && rows ? f.Run : f.Strip; f.WidthFrom = own ? "typed" : double.IsNaN(f.Width) ? "" : f.Role == FloorRole.Joist && rows ? "the joists in the model" : !double.IsNaN(f.Left) && !double.IsNaN(f.Right) ? "average distance to the parallel beams on both sides" : "distance to the parallel beam on one side";
            if (f.Role != FloorRole.Joist) { f.Spacing = double.NaN; f.SpacingFrom = ""; return; }
            f.Spacing = set ? spacing : rows ? f.Strip : usualSpacing; f.SpacingFrom = set ? "typed" : rows ? "the model" : "usual value, the model has no joists here";
        }
    }
}
