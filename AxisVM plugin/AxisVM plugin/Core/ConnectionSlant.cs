using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Screws at an angle through the end of a member that slopes, is turned in plan, or meets a sloping beam: every screw as a line against the real wood. mm; x square to the face of the receiving member,
    /// y along it, z up, 0 at its upper side. The screws stand in upright planes through the first member and cross the face with their middle.
    /// </summary>
    internal sealed class Slant
    {
        internal sealed class Screw { public double[] Middle, Head, Point; public bool Hangs, InFirst; }   // InFirst: the point lies in the first member
        public readonly List<Screw> All = new List<Screw>(); private readonly JointInput q; private readonly double half, cs, ss, ck, sk, rise;

        public Slant(JointInput q, double half)
        {
            this.q = q; this.half = half; double s = q.Slope * Math.PI / 180, k = q.Skew * Math.PI / 180, t = q.Angle * Math.PI / 180, si = Math.Sin(t), co = Math.Cos(t), H = q.A.H; cs = Math.Cos(s); ss = Math.Sin(s); ck = Math.Cos(k); sk = Math.Sin(k); rise = q.B.Upright ? 0 : Math.Tan(q.Slope2 * Math.PI / 180); bool top = !q.B.Upright;
            foreach (double at in Enumerable.Range(0, q.Columns).Select(i => (i - (q.Columns - 1) / 2.0) * q.A2)) foreach (bool hangs in q.Crossed ? new[] { true, false } : new[] { true })
            {
                double y = (at + (q.Crossed ? (hangs ? -q.A2 : q.A2) / 4 : 0)) / ck, low = -H / 2 - H / (2 * cs), high = -H / 2 + H / (2 * cs), z = top ? y * rise - half * si : hangs ? low + half * si : high - half * si; int way = top && hangs ? 1 : -1; double[] d = { way * co * ck, way * co * sk, !top && hangs ? si : -si }, m = { 0, y, z };
                All.Add(new Screw { Middle = m, Head = Go(m, d, -half), Point = Go(m, d, half), Hangs = hangs, InFirst = way > 0 });
            }
        }
        private static double[] Go(double[] p, double[] d, double t) { return p.Select((v, i) => v + d[i] * t).ToArray(); }
        private static double[] Mid(double[] a, double[] b, double part) { return a.Select((v, i) => v + (b[i] - v) * part).ToArray(); }
        /// <summary>Above the axis of the first member, square to it.</summary>
        private double Up(double[] p) { return -(p[0] * ck + p[1] * sk) * ss + (p[2] + q.A.H / 2) * cs; }
        private static double[] First(Screw w) { return w.InFirst ? w.Point : w.Head; }
        private static double[] Other(Screw w) { return w.InFirst ? w.Head : w.Point; }

        /// <summary>From the middle of the thread in the first member to its cut end, along the grain.</summary>
        public double ToEnd { get { return All.Min(w => First(w)[0] / 2 / (cs * ck)); } }
        /// <summary>Depth the first member needs: the point so far inside, the head at least level with the surface.</summary>
        public double Depth(double inside) { return All.Max(w => q.A.H / 2 + Math.Abs(Up(First(w))) + (w.InFirst ? inside : 0)); }
        /// <summary>How deep the heads in the first member lie below its surface.</summary>
        public double Sunk { get { return All.Where(w => !w.InFirst).Select(w => q.A.H / 2 - Math.Abs(Up(w.Head))).DefaultIfEmpty(0).Max(); } }
        public double Into { get { return All.Max(w => -Other(w)[0]); } }
        /// <summary>Post: from a place along its part of the screw (1: the end) to its side.</summary>
        public double Beside(double part) { return Math.Max(0, All.Min(w => q.B.Face / 2 - Math.Abs(Mid(w.Middle, Other(w), part)[1]))); }

        /// <summary>From the edge the force points to, to the far end of the thread. down: the first member presses down, its upper edge is the loaded one.</summary>
        public double Split25(bool down, double d, double post)
        {
            if (q.B.Upright && down) return post / cs; return All.Where(w => w.Hangs).Max(w => { double end = Up(Mid(w.Middle, First(w), w.InFirst ? 1 - d / half : 1)), face = Up(w.Middle); return q.A.H / 2 - (down ? Math.Min(end, face) : -Math.Max(end, face)); });
        }
        /// <summary>The same to the middle of the thread of the screw that is pulled: the one that hangs the member up, or its partner against uplift.</summary>
        public double Split04(bool down) { List<Screw> some = All.Where(w => w.Hangs == down).ToList(); if (some.Count == 0) some = All; return q.A.H / 2 + (down ? -1 : 1) * (down ? some.Min(w => Up(Mid(w.Middle, First(w), 0.5))) : some.Max(w => Up(Mid(w.Middle, First(w), 0.5)))); }

        /// <summary>For the picture, which lifts everything along a sloping receiving beam by itself.</summary>
        public double[] Drawn(double[] p) { return new[] { p[0], p[1], p[2] - p[1] * rise }; }
    }
}
