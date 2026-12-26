using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>Flat steel plates that join members in one plane: one or two in slots, or one on each side.</summary>
    public enum PlateSet { Middle, TwoMiddle, Outside }

    /// <summary>One member at a plate, mm, in the plane of the joint. T: its axis away from the joint, W: a quarter turn on from it. C: from the joint point to the middle of its fasteners. Start: where its wood begins, NaN when it runs through.</summary>
    public sealed class PlatePlace
    {
        public JointLayer L; public double[] T, W; public double C, Start, Half, Wide; public int Rows, Columns; public List<double[]> Own = new List<double[]>(), At = new List<double[]>();
        public double[] Out(double u, double w) { return new[] { T[0] * u + W[0] * w, T[1] * u + W[1] * w }; }
    }

    /// <summary>Where members, fasteners and plate lie.</summary>
    public sealed class PlateLayout
    {
        public List<PlatePlace> Places = new List<PlatePlace>(); public List<double[]> Outline; public PlatePlace Main; public double Hole, E1, E2;

        public static PlateLayout Of(JointInput q)
        {
            List<JointLayer> L = q.Layers; if (L == null || L.Count < 2) throw new ArgumentException("Enter two members or more."); if (q.First == null || q.First.Type != "Bolt" && q.First.Type != "Dowel") throw new ArgumentException("Choose a bolt or a dowel."); if (L.Count(l => l.Here || l.Through) > 1) throw new ArgumentException("Only one member can go past the joint point: the others stop before it.");
            PlateLayout p = new PlateLayout(); double d = q.First.D; p.Hole = q.First.Type == "Bolt" ? d + (d <= 14 ? 1 : d <= 24 ? 2 : 3) : d + 1; p.E1 = q.E1 > 0 ? q.E1 : Math.Ceiling(2 * p.Hole / 5 - 1e-9) * 5; p.E2 = q.E2 > 0 ? q.E2 : Math.Ceiling(1.5 * p.Hole / 5 - 1e-9) * 5;
            foreach (JointLayer l in L)
            {
                double a = l.Angle * Math.PI / 180; PlatePlace m = new PlatePlace { L = l, T = new[] { Math.Cos(a), Math.Sin(a) }, W = new[] { -Math.Sin(a), Math.Cos(a) }, Rows = l.Rows > 0 ? l.Rows : q.Rows, Columns = l.Columns > 0 ? l.Columns : q.Columns }; if (m.Rows < 1 || m.Columns < 1) throw new ArgumentException(l.Name + ": there has to be at least one fastener.");
                m.Half = (m.Columns - 1) * q.A1 / 2; m.Wide = (m.Rows - 1) * q.A2 / 2; p.Places.Add(m); if (l.Here || l.Through) p.Main = m;
            }
            foreach (PlatePlace m in p.Places)
            {
                if (m == p.Main) { m.Start = m.L.Through ? double.NaN : -m.Half - m.L.End; } else { m.Start = p.Clear(m, q.Gap); m.C = m.Start + m.L.End + m.Half; }
                for (int i = 0; i < m.Rows; i++) for (int j = 0; j < m.Columns; j++) { double[] o = { j * q.A1 - m.Half, i * q.A2 - m.Wide }; m.Own.Add(o); m.At.Add(m.Out(m.C + o[0], o[1])); }
            }
            List<double[]> corners = p.Places.SelectMany(m => new[] { -1, 1 }.SelectMany(s => new[] { -1, 1 }.Select(z => m.Out(m.C + s * (m.Half + p.E1), z * (m.Wide + p.E2))))).ToList(); if (p.Main == null) corners.Add(new double[] { 0, 0 }); p.Outline = Hull(corners); return p;
        }

        /// <summary>From the joint point to the square cut end of a member, so that it stays clear of all others.</summary>
        private double Clear(PlatePlace m, double gap)
        {
            double most = 0;
            foreach (PlatePlace o in Places)
            {
                if (o == m) continue; double c = m.T[0] * o.T[0] + m.T[1] * o.T[1], s = Math.Abs(m.T[0] * o.T[1] - m.T[1] * o.T[0]), h = m.L.M.H / 2, x;
                if (s < 0.02) { if (c > 0 || o.L.Through) throw new ArgumentException(m.L.Name + " and " + o.L.Name + " lie on the same line. Give one of them another angle."); x = o == Main ? o.Half + o.L.End + gap : gap / 2; }
                else x = Math.Max(0, (o.L.M.H / 2 + h * (o == Main ? Math.Abs(c) : c)) / s) + gap; most = Math.Max(most, x);
            }
            return most;
        }

        public static List<double[]> Hull(IEnumerable<double[]> points)
        {
            List<double[]> p = points.OrderBy(x => x[0]).ThenBy(x => x[1]).ToList(); Func<IEnumerable<double[]>, List<double[]>> half = seq =>
            {
                List<double[]> o = new List<double[]>(); foreach (double[] x in seq) { while (o.Count > 1 && (o[o.Count - 1][0] - o[o.Count - 2][0]) * (x[1] - o[o.Count - 2][1]) - (o[o.Count - 1][1] - o[o.Count - 2][1]) * (x[0] - o[o.Count - 2][0]) <= 1e-6) o.RemoveAt(o.Count - 1); o.Add(x); } o.RemoveAt(o.Count - 1); return o;
            };
            List<double[]> all = half(p); p.Reverse(); all.AddRange(half(p)); return all;
        }

        /// <summary>From a point inside to the outline in a direction.</summary>
        public double Ray(double[] p, double x, double z)
        {
            double least = double.MaxValue; for (int i = 0; i < Outline.Count; i++) { double[] a = Outline[i], b = Outline[(i + 1) % Outline.Count]; double nx = b[1] - a[1], nz = a[0] - b[0], to = nx * x + nz * z; if (to > 1e-12 * Math.Sqrt(nx * nx + nz * nz)) least = Math.Min(least, (nx * (a[0] - p[0]) + nz * (a[1] - p[1])) / to); } return least == double.MaxValue ? 0 : least;
        }
        /// <summary>Shortest way from a point inside to the outline.</summary>
        public double Edge(double[] p) { return Enumerable.Range(0, Outline.Count).Min(i => { double[] a = Outline[i], b = Outline[(i + 1) % Outline.Count]; double dx = b[0] - a[0], dz = b[1] - a[1]; return (dx * (p[1] - a[1]) - dz * (p[0] - a[0])) / Math.Sqrt(dx * dx + dz * dz); }); }
        /// <summary>Where the line n · p = o runs through the plate: from, to along (-n_z, n_x).</summary>
        public double[] Chord(double nx, double nz, double o)
        {
            double low = double.MaxValue, high = double.MinValue; Action<double> hit = v => { low = Math.Min(low, v); high = Math.Max(high, v); }; for (int i = 0; i < Outline.Count; i++) { double[] a = Outline[i], b = Outline[(i + 1) % Outline.Count]; double da = nx * a[0] + nz * a[1] - o, db = nx * b[0] + nz * b[1] - o, ta = -nz * a[0] + nx * a[1], tb = -nz * b[0] + nx * b[1]; if (Math.Abs(da) < 1e-9) hit(ta); if (da * db < 0) hit(ta + (tb - ta) * da / (da - db)); } return low > high ? new double[] { 0, 0 } : new[] { low, high };
        }
        /// <summary>Length of plate that nothing holds between the last fasteners of a member and those of the member that receives; without one, to the joint point and on to the member opposite.</summary>
        public double Free(PlatePlace m)
        {
            double own = m.C - m.Half; if (Main != null) return Math.Max(0, own - Main.At.Max(x => x[0] * m.T[0] + x[1] * m.T[1])); return own + Places.Where(o => o != m).Select(o => new { c = -(o.T[0] * m.T[0] + o.T[1] * m.T[1]), x = o.C - o.Half }).Where(o => o.c > 0).Select(o => o.c * o.x).DefaultIfEmpty(0).Max();
        }
    }

    public static partial class JointDesign
    {
        /// <summary>f_y and f_u of EN 1993-1-1, Table 3.1, up to 40 mm.</summary>
        public static readonly Dictionary<string, double[]> PlateSteel = new Dictionary<string, double[]> { { "S235", new double[] { 235, 360 } }, { "S275", new double[] { 275, 430 } }, { "S355", new double[] { 355, 490 } } };

        /// <summary>What one member puts on the plates: local forces (N) and moment (Nmm) at the middle of its fasteners, and the wood behind and in front of them.</summary>
        private sealed class PlateLoad { public double[] F = new double[2]; public double M; public double[] Back; }

        /// <summary>
        /// Members on flat steel plates in one plane, at any angles, with N, V and moment. Every group takes the forces of its member at its own middle, elastically by the distance to it.
        /// The member that goes past the joint point receives what all others bring; without one the forces have to be in balance. Contact between the members is not counted.
        /// </summary>
        private static void Plates(JointInput q, JointForce f, double k, double kc, JointResult r)
        {
            List<JointLayer> L = q.Layers; PlateLayout lay = PlateLayout.Of(q); Fastener p = q.First; bool inside = q.Plates != PlateSet.Outside, two = q.Plates == PlateSet.TwoMiddle; int count = q.Plates == PlateSet.Middle ? 1 : 2; if (f.Layers == null || f.Layers.Count != L.Count) throw new ArgumentException("Every member needs its force."); foreach (JointLayer l in L) if (double.IsNaN(l.M.RhoK)) throw new ArgumentException("The material of " + l.Name + " has no density ρ_k."); if (!(q.Steel > 0)) throw new ArgumentException("The thickness of the plate has to be above 0."); if (q.Steel > 40) throw new ArgumentException("Plates up to 40 mm are covered.");
            if (!inside && p.Type != "Bolt") throw new ArgumentException("Plates on the outside need bolts: a dowel would fall out."); if (!inside && L.Max(l => l.M.B) - L.Min(l => l.M.B) > 1) throw new ArgumentException("Plates on the outside need members of the same width."); if (inside && L.Max(l => l.M.B) - L.Min(l => l.M.B) > 1) r.Notes.Add("The members have different widths; the plates lie in the middle of each.");
            r.Layout = lay; double most = f.Layers.Max(x => Math.Sqrt(x[0] * x[0] + x[1] * x[1])), arm = lay.Places.Max(m => m.C + m.Half + m.Wide) / 1e3, top = Math.Max(most, f.Layers.Max(x => Math.Abs(At(x, 2))) / Math.Max(arm, 0.05)); double[] rest = { f.Layers.Sum(x => x[0]), f.Layers.Sum(x => x[1]), f.Layers.Sum(x => At(x, 2)) }; double off = Math.Max(Math.Sqrt(rest[0] * rest[0] + rest[1] * rest[1]), Math.Abs(rest[2]) / Math.Max(arm, 0.05));
            if (lay.Main == null && off > Math.Max(0.02 * top, 0.05)) { Add(r, "Balance of the forces", "statics", "kN", off, double.NaN, "No member goes past the joint, so the forces and moments have to add up to zero. A member, a support or a load is missing, or let one member go past.", false); foreach (PlatePlace m in lay.Places) PlatePins(q, lay, m, null, r); return; }
            if (lay.Main != null && off > Math.Max(0.02 * top, 0.05)) { string note = lay.Main.L.Name + " takes what the others bring. Its own forces differ: a support or a load acts at this joint as well."; r.Notes.Add(note); }
            if (Math.Abs(f.Side) > Math.Max(0.05 * top, 0.05)) Add(r, "Force square to the plates", "", "kN", Math.Abs(f.Side), double.NaN, "The members bring a force out of the plane of the plates. Neither the plates nor the fasteners are checked for it.", false);
            if (Math.Abs(f.Twist) > Math.Max(0.05 * f.Layers.Max(x => Math.Abs(At(x, 2))), 0.05 * top * Math.Max(arm, 0.05) + 0.02)) Add(r, "Moment out of the plane of the plates", "", "kNm", Math.Abs(f.Twist), double.NaN, "The plates bend or twist out of their plane. That is not checked.", false);
            PlateLoad[] own = lay.Places.Select((m, i) =>
            {
                double[] g = f.Layers[i]; if (m == lay.Main) { g = new double[3]; for (int j = 0; j < L.Count; j++) if (j != i) for (int c = 0; c < 3; c++) g[c] -= At(f.Layers[j], c); } double cx = m.T[0] * m.C, cz = m.T[1] * m.C; PlateLoad o = new PlateLoad { F = new[] { (g[0] * m.T[0] + g[1] * m.T[1]) * 1e3, (g[0] * m.W[0] + g[1] * m.W[1]) * 1e3 }, M = (At(g, 2) * 1e3 - (cx * g[1] - cz * g[0])) * 1e3 };
                if (m == lay.Main && m.L.Through && f.Back != null) o.Back = new[] { (f.Back[0] * m.T[0] + f.Back[1] * m.T[1]) * 1e3, (f.Back[0] * m.W[0] + f.Back[1] * m.W[1]) * 1e3, f.Back[2] * 1e6 }; else if (m == lay.Main && !m.L.Through) o.Back = new double[3]; return o;
            }).ToArray();
            List<Group> groups = new List<Group>(); for (int i = 0; i < L.Count; i++) groups.Add(AtPlate(q, lay, lay.Places[i], own[i], inside, two, k, kc, r)); PlateBody(q, lay, groups, own, count, r); r.Notes.Add("Not checked: a force square to the plates, pressure where members touch, welds between plates, and the slip of the plates in their holes.");
        }
        private static double At(double[] v, int i) { return v.Length > i ? v[i] : 0; }

        /// <summary>Thickness of the outer pieces of wood and of the one between two plates.</summary>
        private static double[] Pieces(JointInput q, JointMember m)
        {
            if (q.Plates == PlateSet.Outside) return new[] { m.B, 0 }; if (q.Plates == PlateSet.Middle) return new[] { (m.B - q.Steel) / 2, 0 }; double t = q.Outer > 0 ? q.Outer : (m.B - 2 * q.Steel) / 4, mid = m.B - 2 * q.Steel - 2 * t; return new[] { t, mid };
        }

        /// <summary>The fasteners of one member and the wood around them.</summary>
        private static Group AtPlate(JointInput q, PlateLayout lay, PlatePlace m, PlateLoad o, bool inside, bool two, double k, double kc, JointResult r)
        {
            Fastener p = q.First; JointMember a = m.L.M; string who = m.L.Name; double[] t = Pieces(q, a); if (t[0] <= 0 || two && t[1] <= 0) throw new ArgumentException(who + " is too thin for " + (two ? "two plates." : "the plate.")); bool ends = !m.L.Through;
            Group g = new Group { F = p, M1 = a, Steel = q.Steel, Pitch1 = q.A1, Fx = -o.F[0], Fz = -o.F[1], M = -o.M, At = m.Own, T1 = t[0], T2 = t[0], Inner = t[1], Joint = inside ? ShearJoint.SteelInside : ShearJoint.SteelOutside, Planes = two ? 4 : 2 }; if (!inside) { g.Fax = Rope(r, p, a.B, a.B, a, null, q.Steel); g.FaxWork = RopeWork(r, p, a.B, a.B, a, null, q.Steel); } else { g.Fax = Rope(r, p, t[0], t[0], a, a, q.Steel); g.FaxWork = RopeWork(r, p, t[0], t[0], a, a, q.Steel); }
            g.Solve(kc, who, r); double low = a.H / 2 - m.Wide; g.Distances(a, false, 1, ends ? m.L.End : double.NaN, low, low, q.A1, q.A2, false, who, r); PlatePins(q, lay, m, g, r); double hole = p.Type == "Bolt" ? p.D + 1 : p.D, wood = 2 * t[0] + t[1]; if (!inside) wood = a.B;

            if (m.At.Count == 1 && Math.Abs(o.M) > Math.Sqrt(o.F[0] * o.F[0] + o.F[1] * o.F[1]) + 1e4) Add(r, who + ": moment on one fastener", "statics", "kNm", Math.Abs(o.M) / 1e6, 0, "One fastener turns and takes no moment. Use two or more.", false);

            // across the grain: column by column, from behind the fasteners to the member's far side
            int nc = m.Columns, nr = m.Rows; double[] across = Enumerable.Range(0, nc).Select(j => Enumerable.Range(0, nr).Sum(i => g.Z[i * nc + j])).ToArray(); double run = 0, lo = 0, hi = 0, worst = 0; foreach (double c in across) { run += c; lo = Math.Min(lo, run); hi = Math.Max(hi, run); worst = Math.Max(worst, Math.Max(run - lo, hi - run)); }
            Split(r, who, worst, wood, a.H, a.H / 2 + m.Wide, kc, a, ends ? m.L.End : double.NaN);
            double[] starts = o.Back != null ? new[] { o.Back[1] } : ends ? new double[] { 0 } : new[] { 0, o.F[1] }; double shear = 0; foreach (double s0 in starts) { double v = s0; shear = Math.Max(shear, Math.Abs(v)); foreach (double c in across) { v += c; shear = Math.Max(shear, Math.Abs(v)); } }
            double kv = a.Lvl ? 1 : r.New ? ConnectionMath25.ShearFactor(a.Glulam, false, a.H, a.Fv) : 0.67, vrd = kv * a.Fv * wood * a.H / 1.5 * k / a.GammaM / 1e3; Add(r, who + ": shear inside the group", C(r, "6.1.7 (6.13)", "(8.28)"), "kN", shear / 1e3, vrd, double.IsNaN(a.Fv) ? "The material has no f_v,k." : "", false, s => { double kk = r.New ? ShearFactorSteps(s, a, a.H) : s("k_v = " + (a.Lvl ? "1" : "0.67"), "", "k_cr, 6.1.7(2)", kv); s("V_Rd = k_v*f_v.k*b*h/1.5*k_mod/(gamma_M*1000)", "kN", "b without the slots", vrd, "k_v", kk, "f_v.k", a.Fv, "b", wood, "h", a.H, "k_mod", r.Kmod, "gamma_M", a.GammaM); });
            if (!ends && o.Back == null) r.Notes.Add(who + " runs through: its shear inside the group is taken for the worse of its two sides free, and its section at the holes is not checked. With the forces of the model both are.");

            // along the grain, towards the end: the row that pulls hardest, as if all did
            double pull = ends ? nr * Enumerable.Range(0, nr).Max(i => -Enumerable.Range(0, nc).Sum(j => g.X[i * nc + j])) : 0; if (pull > 1) Torn(q, m, g, a, pull, t, hole, inside, two, k, kc, r);

            // what is left of the member at the holes
            double net = a.H - nr * hole, area = wood * net, inertia = wood * (Math.Pow(a.H, 3) / 12 - Enumerable.Range(0, nr).Sum(i => { double y = i * q.A2 - m.Wide; return Math.Pow(hole, 3) / 12 + hole * y * y; })), modulus = inertia / (a.H / 2); if (net <= 0) { Add(r, who + ": section at the holes", C(r, "5.2", "7.2.3"), "", 1, 0, "The holes leave no wood.", false); return g; }
            List<double[]> cuts = new List<double[]>(); double front0 = o.F[0], front1 = o.F[1], frontM = o.M; if (o.Back != null) { front0 -= o.Back[0]; front1 -= o.Back[1]; double backM = o.Back[2]; frontM -= backM; cuts.Add(new[] { -o.Back[0], backM + m.Half * o.Back[1] }); } if (ends || o.Back != null) cuts.Add(new[] { front0, frontM - m.Half * front1 });
            if (cuts.Count > 0)
            {
                Func<double[], double> use = c => Math.Abs(c[0]) / area / ((c[0] > 0 ? a.Ft : a.Fc) * k / a.GammaM) + Math.Abs(c[1]) / modulus / (a.Fm * k / a.GammaM); double[] w = cuts.OrderByDescending(use).First(); bool tie = w[0] > 0; double eta = use(w); Add(r, who + ": section at the holes", tie ? C(r, "(6.17), 5.2", "8.1.9") : C(r, "(6.19), 5.2, linear", "8.1.10, linear"), "", eta, 1, double.IsNaN(eta) ? "The material has no f_t,0,k, f_c,0,k or f_m,k." : "", false, s =>
                {
                    double A = s("A_net = b*(h - n_r*d_0)", "mm²", "b without the slots", area, "b", wood, "h", a.H, "n_r", nr, "d_0", hole), sum = Enumerable.Range(0, nr).Sum(i => Math.Pow(i * q.A2 - m.Wide, 2)), W = s("W_net = b*(h^3/12 - n_r*d_0^3/12 - d_0*S_y)/(h/2)", "mm³", "S_y: sum of y² of the holes", modulus, "b", wood, "h", a.H, "n_r", nr, "d_0", hole, "S_y", sum); string fn = tie ? "f_t.0.k" : "f_c.0.k";
                    s("eta = (1000*N/A_net/" + fn + " + 10^6*M/W_net/f_m.k)*gamma_M/k_mod", "", tie ? "tension" : "compression", eta, "N", Math.Abs(w[0]) / 1e3, "A_net", A, fn, tie ? a.Ft : a.Fc, "M", Math.Abs(w[1]) / 1e6, "W_net", W, "f_m.k", a.Fm, "gamma_M", a.GammaM, "k_mod", r.Kmod);
                });
            }
            double ku = Stiffness(r, p, a.RhoMean, a.RhoMean, false, true, g.Planes, 1, 1, 0), kw = Stiffness(r, p, a.RhoMean, a.RhoMean, false, true, g.Planes, 1, 1, 90); g.Turn = m.Own.Sum(x => ku * x[1] * x[1] + kw * x[0] * x[0]) / 1e6; return g;
        }

        /// <summary>Row, block and plug shear of a member that ends. Between several pieces of wood the force goes by thickness, (11.39).</summary>
        private static void Torn(JointInput q, PlatePlace m, Group g, JointMember a, double N, double[] t, double hole, bool inside, bool two, double k, double kc, JointResult r)
        {
            string who = m.L.Name; double all = 2 * t[0] + t[1], d = q.First.D;
            if (r.New) { if (!inside) Brittle(r, who, a, N, 1, a.B, true, q.Steel, m.Columns, m.Rows, q.A1, q.A2, m.L.End, hole, d, true); else { Brittle(r, two ? who + ", outer pieces" : who, a, N * 2 * t[0] / all, 2, t[0], false, q.Steel, m.Columns, m.Rows, q.A1, q.A2, m.L.End, hole, d, true); if (two) Brittle(r, who + ", middle piece", a, N * t[1] / all, 1, t[1], true, q.Steel, m.Columns, m.Rows, q.A1, q.A2, m.L.End, hole, d, true); } return; }
            Action<string, double, double, ShearJoint, bool> old = (name, wide, share, joint, slot) =>
            {
                JointInput one = q.Copy(); one.Rows = m.Rows; one.Columns = m.Columns; one.A3 = m.L.End; one.Second = null; JointMember w = a.Copy(); w.B = wide; Group h = new Group { F = q.First, Joint = joint, T1 = slot ? t[0] : wide, T2 = wide, Fax = g.Fax }; JointResult x = new JointResult { Kmod = r.Kmod, GammaM = r.GammaM, New = r.New, Duration = r.Duration }; Net(one, w, h, share, k, slot, false, x);
                foreach (JointRow y in x.Rows.Where(y => !y.Row.Name.EndsWith("net section"))) { y.Row.Name = y.Row.Name.Replace("First member", name); r.Rows.Add(y); }
            };
            if (!inside) old(who, a.B, N, ShearJoint.SteelOutside, false); else { old(two ? who + ", outer pieces" : who, 2 * t[0] + q.Steel, N * 2 * t[0] / all, ShearJoint.SteelInside, true); if (two) old(who + ", middle piece", t[1], N * t[1] / all, ShearJoint.SteelOutside, false); }
        }

        private static void PlatePins(JointInput q, PlateLayout lay, PlatePlace m, Group g, JointResult r)
        {
            double y = m.L.M.B / 2 + (q.Plates == PlateSet.Outside ? q.Steel : 0); for (int i = 0; i < m.At.Count; i++) r.Pins.Add(new JointPin { P = new[] { m.At[i][0], -y, m.At[i][1] }, Q = new[] { m.At[i][0], y, m.At[i][1] }, D = q.First.D, Head = Head(q.First), HeadBoth = q.First.Type == "Bolt", Use = g == null || g.Use == null ? double.NaN : g.Use[i] });
        }

        // ------------------------------------------------------------------ the plate itself, EN 1993-1-1 and EN 1993-1-8

        private static double[] Factors(double end, double pitch, double edge, double gauge, int inRow, int rows, double d0, double fub, double fu)
        {
            double ab = Math.Min(Math.Min(end / (3 * d0), inRow > 1 ? pitch / (3 * d0) - 0.25 : 1), Math.Min(double.IsNaN(fub) ? 1 : fub / fu, 1)), k1 = Math.Min(Math.Min(2.8 * edge / d0 - 1.7, 2.5), rows > 1 ? 1.4 * gauge / d0 - 1.7 : 2.5); return new[] { Math.Max(0, k1), Math.Max(0, ab) };
        }
        /// <summary>Buckling curve c, EN 1993-1-1 (6.49).</summary>
        public static double CurveC(double slender) { if (slender <= 0.2) return 1; double f = 0.5 * (1 + 0.49 * (slender - 0.2) + slender * slender); return Math.Min(1, 1 / (f + Math.Sqrt(f * f - slender * slender))); }

        private static void PlateBody(JointInput q, PlateLayout lay, List<Group> groups, PlateLoad[] own, int plates, JointResult r)
        {
            double[] s0; if (!PlateSteel.TryGetValue(q.SteelGrade ?? "", out s0)) throw new ArgumentException("The steel of the plate has to be " + string.Join(", ", PlateSteel.Keys) + "."); double fy = s0[0], fu = s0[1], g2 = 1.25, t = q.Steel, d0 = lay.Hole, d = q.First.D, fub = Fu(q.First), E = 210000, eps = Math.PI * Math.Sqrt(E / fy); string on = plates == 2 ? ", one of two plates" : "";
            List<double[]> P = new List<double[]>(), F = new List<double[]>(); for (int i = 0; i < groups.Count; i++) { PlatePlace m = lay.Places[i]; for (int j = 0; j < m.At.Count; j++) { double x = -groups[i].X[j] / plates, z = -groups[i].Z[j] / plates; P.Add(m.At[j]); F.Add(new[] { x * m.T[0] + z * m.W[0], x * m.T[1] + z * m.W[1] }); } }

            // bearing, block tearing, strip and buckling, member by member: the worst stays
            JointRow bearing = null, block = null, strip = null, buckle = null, between = null; Func<JointRow, string, string, string, double, double, Action<WorkStep>, JointRow> put = (old, name, clause, unit, ed, rd, work) => { if (old != null && old.Row.Eta >= (rd > 1e-9 ? ed / rd : 9.99)) return old; JointResult x = new JointResult(); Add(x, name, clause, unit, ed, rd, "", false, work); return x.Rows[0]; };
            for (int i = 0; i < groups.Count; i++)
            {
                PlatePlace m = lay.Places[i]; Group g = groups[i]; string at = "at " + m.L.Name + on; int nc = m.Columns, nr = m.Rows;
                for (int j = 0; j < m.At.Count; j++)
                {
                    double fx = -g.X[j] / plates, fz = -g.Z[j] / plates, size = Math.Sqrt(fx * fx + fz * fz); if (size < 1) continue; double[] c = m.At[j]; double up = lay.Ray(c, m.T[0], m.T[1]), down = lay.Ray(c, -m.T[0], -m.T[1]), left = lay.Ray(c, m.W[0], m.W[1]), right = lay.Ray(c, -m.W[0], -m.W[1]), eu = fx >= 0 ? up : down, ew = fz >= 0 ? left : right; double[] a = Factors(eu, q.A1, Math.Min(left, right), q.A2, nc, nr, d0, fub, fu), b = Factors(ew, q.A2, Math.Min(up, down), q.A1, nr, nc, d0, fub, fu); double Ru = a[0] * a[1] * fu * d * t / g2, Rw = b[0] * b[1] * fu * d * t / g2, eta = Math.Sqrt(Math.Pow(Math.Abs(fx) < 1e-6 ? 0 : fx / Math.Max(Ru, 1e-6), 2) + Math.Pow(Math.Abs(fz) < 1e-6 ? 0 : fz / Math.Max(Rw, 1e-6), 2));
                    bearing = put(bearing, "Plate: bearing at the holes", "EN 1993-1-8 Table 3.4", "", eta, 1, s => { double ru = s("F_b.u.Rd = k_1.u*alpha_b.u*f_u*d*t/(gamma_M2*1000)", "kN", "along the member, " + at, Ru / 1e3, "k_1.u", a[0], "alpha_b.u", a[1], "f_u", fu, "d", d, "t", t, "gamma_M2", g2), rw = s("F_b.w.Rd = k_1.w*alpha_b.w*f_u*d*t/(gamma_M2*1000)", "kN", "across it", Rw / 1e3, "k_1.w", b[0], "alpha_b.w", b[1], "f_u", fu, "d", d, "t", t, "gamma_M2", g2); s("eta = sqrt((F_u/F_b.u.Rd)^2 + (F_w/F_b.w.Rd)^2)", "", "one hole", eta, "F_u", Math.Abs(fx) / 1e3, "F_b.u.Rd", ru, "F_w", Math.Abs(fz) / 1e3, "F_b.w.Rd", rw); });
                }
                double along = nr * Enumerable.Range(0, nr).Max(y => { double v = -Enumerable.Range(0, nc).Sum(j => g.X[y * nc + j]); return m == lay.Main ? Math.Abs(v) : v; }) / plates, over = nc * Enumerable.Range(0, nc).Max(j => Math.Abs(Enumerable.Range(0, nr).Sum(y => g.Z[y * nc + j]))) / plates; along = Math.Max(0, along);
                double front = m.At.Min(c => Math.Min(lay.Ray(c, m.T[0], m.T[1]), 1e9)), backs = m.At.Min(c => lay.Ray(c, -m.T[0], -m.T[1])), ex = m == lay.Main ? Math.Min(front, backs) : front, ez = m.At.Min(c => Math.Min(lay.Ray(c, m.W[0], m.W[1]), lay.Ray(c, -m.W[0], -m.W[1])));
                Func<double, double, double, double, int, int, double[]> tear = (e, pitch, side, gauge, n, rows) => { double av = Math.Max(0, t * (e + (n - 1) * pitch - (n - 0.5) * d0)), at1 = Math.Max(0, t * ((rows - 1) * (gauge - d0))), at2 = Math.Max(0, t * (side + (rows - 1) * gauge - (rows - 0.5) * d0)); double v1 = rows > 1 ? fu * at1 / g2 + fy * 2 * av / Math.Sqrt(3) : double.MaxValue, v2 = 0.5 * fu * at2 / g2 + fy * av / Math.Sqrt(3); return v1 < v2 ? new[] { v1, at1, 2 * av, 1 } : new[] { v2, at2, av, 0.5 }; };
                double[] bu = tear(ex, q.A1, ez, q.A2, nc, nr), bw = tear(ez, q.A2, ex, q.A1, nr, nc); double tu = along / Math.Max(bu[0], 1e-6) + over / Math.Max(bw[0], 1e-6); if (along + over > 1) block = put(block, "Plate: block tearing", "EN 1993-1-8 (3.9), (3.10)", "", tu, 1, s => { double x = s("V_eff.u = (c_u*f_u*A_nt.u/gamma_M2 + f_y*A_nv.u/sqrt(3))/1000", "kN", "along the member, " + at + "; c 0.5 for a block at one edge", bu[0] / 1e3, "c_u", bu[3], "f_u", fu, "A_nt.u", bu[1], "gamma_M2", g2, "f_y", fy, "A_nv.u", bu[2]), z = s("V_eff.w = (c_w*f_u*A_nt.w/gamma_M2 + f_y*A_nv.w/sqrt(3))/1000", "kN", "across it", bw[0] / 1e3, "c_w", bw[3], "f_u", fu, "A_nt.w", bw[1], "gamma_M2", g2, "f_y", fy, "A_nv.w", bw[2]); s("eta = F_u/V_eff.u + F_w/V_eff.w", "", "hardest row and column, as if all did", tu, "F_u", along / 1e3, "V_eff.u", x, "F_w", over / 1e3, "V_eff.w", z); });
                if (m == lay.Main) continue;

                double u0 = m.C - m.Half; double[] mid = m.Out(u0, 0), ch = lay.Chord(m.T[0], m.T[1], u0); double tm = -m.T[1] * mid[0] + m.T[0] * mid[1], room = 2 * Math.Min(ch[1] - tm, tm - ch[0]), rows0 = nr > 1 ? 2 * m.Wide : nc > 1 ? 0 : 3 * d0, wide = Math.Min(rows0 + 2 * Math.Tan(Math.PI / 6) * 2 * m.Half, room); if (wide <= 1) continue; double N = own[i].F[0] / plates, V = own[i].F[1] / plates, M = (own[i].M + m.Half * own[i].F[1]) / plates, A = wide * t, W = wide * wide * t / 6, sn = (Math.Abs(N) / A + Math.Abs(M) / W), sv = Math.Sqrt(Math.Pow(N / A, 2) + 3 * Math.Pow(1.5 * V / A, 2)), su = Math.Max(sn, sv) / fy;
                Func<WorkStep, double> width = s => s("b = min(b_0 + 2*l_g/sqrt(3), b_max)", "mm", "spread at 30°, " + at, wide, "b_0", rows0, "l_g", 2 * m.Half, "b_max", room);
                strip = put(strip, "Plate: strip at the last fasteners", "EN 1993-1-1 6.2.1(5)", "", su, 1, s => { double b = width(s), x = s("sigma = 1000*N/(b*t) + 6*10^6*M/(b^2*t)", "N/mm²", "edge", sn, "N", Math.Abs(N) / 1e3, "b", b, "t", t, "M", Math.Abs(M) / 1e6), y = s("sigma_v = sqrt((1000*N/(b*t))^2 + 3*(1500*V/(b*t))^2)", "N/mm²", "middle", sv, "N", Math.Abs(N) / 1e3, "b", b, "t", t, "V", Math.Abs(V) / 1e3); s("eta = max(sigma, sigma_v)/f_y", "", "", su, "sigma", x, "sigma_v", y, "f_y", fy); });
                double comp = Math.Max(0, -N) / A + Math.Abs(M) / W, free = lay.Free(m), lam = 1.2 * free * Math.Sqrt(12) / t / eps, chi = CurveC(lam); if (comp * A < 1) continue;
                buckle = put(buckle, "Plate: buckling", "EN 1993-1-1 (6.49), curve c", "N/mm²", comp, chi * fy, s => { double b = width(s); s("sigma_c = 1000*N_c/(b*t) + 6*10^6*M/(b^2*t)", "N/mm²", "compression with the moment", comp, "N_c", Math.Max(0, -N) / 1e3, "b", b, "t", t, "M", Math.Abs(M) / 1e6); double l = s("lambda = k*L*sqrt(12)/(t*pi*sqrt(210000/f_y))", "", "free length L, k 1.2: the far end can move sideways", lam, "k", 1.2, "L", free, "t", t, "f_y", fy), x = Chi(s, l, chi); s("sigma_b.Rd = chi*f_y", "N/mm²", "γ_M1 1.0", chi * fy, "chi", x, "f_y", fy); });
                if (nc > 1 && q.A1 > 9 * t * Math.Sqrt(235 / fy)) { double l2 = 0.6 * q.A1 * Math.Sqrt(12) / t / eps, c2 = CurveC(l2); between = put(between, "Plate: buckling between fasteners", "EN 1993-1-8 Table 3.3", "N/mm²", comp, c2 * fy, s => { double b = width(s); s("sigma_c = 1000*N_c/(b*t) + 6*10^6*M/(b^2*t)", "N/mm²", "", comp, "N_c", Math.Max(0, -N) / 1e3, "b", b, "t", t, "M", Math.Abs(M) / 1e6); double l = s("lambda = 0.6*a_1*sqrt(12)/(t*pi*sqrt(210000/f_y))", "", "", l2, "a_1", q.A1, "t", t, "f_y", fy), x = Chi(s, l, c2); s("sigma_b.Rd = chi*f_y", "N/mm²", "", c2 * fy, "chi", x, "f_y", fy); }); }
            }
            r.Rows.AddRange(new[] { bearing, block, strip }.Where(x => x != null)); PlateCuts(lay, P, F, t, d0, fy, fu, g2, on, r); r.Rows.AddRange(new[] { buckle, between }.Where(x => x != null));
            Add(r, "Plate: hole to the edge", "EN 1993-1-8 Table 3.3", "mm", 1.2 * d0, P.Min(c => lay.Edge(c)), "", true); double near = double.MaxValue; for (int i = 0; i < P.Count; i++) for (int j = i + 1; j < P.Count; j++) near = Math.Min(near, Math.Sqrt(Math.Pow(P[i][0] - P[j][0], 2) + Math.Pow(P[i][1] - P[j][1], 2))); if (near < double.MaxValue) Add(r, "Plate: between the holes", "EN 1993-1-8 Table 3.3", "mm", 2.2 * d0, near, "", true);
            for (int i = 0; i < groups.Count; i++) if (groups[i].Turn > 0) r.Notes.Add("Rotational stiffness of the fasteners in " + lay.Places[i].L.Name + ": " + groups[i].Turn.ToString("0", CultureInfo.InvariantCulture) + " kNm/rad (K_φ,ser), two thirds of it in the ultimate limit state."); if (lay.Main != null && groups.Count == 2 && groups.All(g => g.Turn > 0)) { r.Turn = 1 / groups.Sum(g => 1 / g.Turn); r.Notes.Add("Both groups in a row, without the plate: " + r.Turn.ToString("0", CultureInfo.InvariantCulture) + " kNm/rad."); }
        }
        private static double Chi(WorkStep s, double lam, double was) { if (lam <= 0.2) return s("chi = 1", "", "lambda up to 0.2", was); double f = s("Phi = 0.5*(1 + 0.49*(lambda - 0.2) + lambda^2)", "", "", Open, "lambda", lam); return s("chi = min(1, 1/(Phi + sqrt(Phi^2 - lambda^2)))", "", "(6.49)", was, "Phi", f, "lambda", lam); }

        /// <summary>Every straight cut through the plate, each 10° and along and across every member, through the holes and between them: what acts on one side of it goes through it.</summary>
        private static void PlateCuts(PlateLayout lay, List<double[]> P, List<double[]> F, double t, double d0, double fy, double fu, double g2, string on, JointResult r)
        {
            List<double[]> dirs = Enumerable.Range(0, 18).Select(i => new[] { Math.Cos(i * Math.PI / 18), Math.Sin(i * Math.PI / 18) }).ToList(); foreach (PlatePlace m in lay.Places) { dirs.Add(m.T); dirs.Add(m.W); } double[] a = null, b = null; double ua = -1, ub = -1;
            foreach (double[] w in dirs)
            {
                List<double> at = P.Select(p => p[0] * w[0] + p[1] * w[1]).OrderBy(x => x).ToList(), keep = new List<double>(); foreach (double x in at) if (keep.Count == 0 || x - keep[keep.Count - 1] > 0.5) keep.Add(x); List<double> stops = keep.Concat(keep.Skip(1).Select((x, i) => (x + keep[i]) / 2)).ToList();
                foreach (double o in stops)
                {
                    double[] c = lay.Chord(w[0], w[1], o); double l = c[1] - c[0]; if (l <= 1) continue; double mid = (c[0] + c[1]) / 2, lost = 0, iLost = 0; foreach (double[] p in P) { double far = p[0] * w[0] + p[1] * w[1] - o; if (Math.Abs(far) >= d0 / 2) continue; double cut = 2 * Math.Sqrt(d0 * d0 / 4 - far * far), y = -p[0] * w[1] + p[1] * w[0] - mid; lost += cut; iLost += cut * cut * cut / 12 + cut * y * y; }
                    double net = Math.Max(0, l - lost), inet = Math.Max(1, l * l * l / 12 - iLost), cx = w[0] * o - w[1] * mid, cz = w[1] * o + w[0] * mid;
                    foreach (double eps in new[] { 1e-4, -1e-4 })
                    {
                        double fx = 0, fz = 0, M = 0; for (int i = 0; i < P.Count; i++) if (P[i][0] * w[0] + P[i][1] * w[1] - o > eps) { fx += F[i][0]; fz += F[i][1]; M += (P[i][0] - cx) * F[i][1] - (P[i][1] - cz) * F[i][0]; } double N = fx * w[0] + fz * w[1], V = -fx * w[1] + fz * w[0], A = l * t, edge = Math.Abs(N) / A + Math.Abs(M) * 6 / (l * l * t), middle = Math.Sqrt(N * N / A / A + 3 * Math.Pow(1.5 * V / A, 2)), x = Math.Max(edge, middle) / fy;
                        if (x > ua) { ua = x; a = new[] { N, V, M, l, edge, middle, Math.Atan2(w[1], w[0]) * 180 / Math.PI }; } if (lost < 1e-6) continue; double sig = Math.Max(0, N / Math.Max(net * t, 1e-9) + Math.Abs(M) * l / 2 / (inet * t)), tau = Math.Abs(V) / Math.Max(net * t, 1e-9), y = Math.Sqrt(Math.Pow(sig / (0.9 * fu / g2), 2) + Math.Pow(tau * Math.Sqrt(3) / (fu / g2), 2)); if (y > ub) { ub = y; b = new[] { N, V, M, l, net, inet, sig, tau, Math.Atan2(w[1], w[0]) * 180 / Math.PI }; }
                    }
                }
            }
            if (a != null) Add(r, "Plate: worst straight cut", "EN 1993-1-1 6.2.1(5)", "", ua, 1, "", false, s => { double x = s("sigma = 1000*N/(L*t) + 6*10^6*M/(L^2*t)", "N/mm²", "edge of the cut" + on, a[4], "N", Math.Abs(a[0]) / 1e3, "L", a[3], "t", t, "M", Math.Abs(a[2]) / 1e6), y = s("sigma_v = sqrt((1000*N/(L*t))^2 + 3*(1500*V/(L*t))^2)", "N/mm²", "its middle", a[5], "N", Math.Abs(a[0]) / 1e3, "L", a[3], "t", t, "V", Math.Abs(a[1]) / 1e3); s("eta = max(sigma, sigma_v)/f_y", "", "γ_M0 1.0", ua, "sigma", x, "sigma_v", y, "f_y", fy); });
            if (b != null) Add(r, "Plate: cut through the holes", "EN 1993-1-1 6.2.3, 6.2.6", "", ub, 1, "", false, s => { double x = s("sigma_n = max(0, 1000*N/(L_n*t) + 10^6*M*L/(2*I_n*t))", "N/mm²", "without the holes" + on, b[6], "N", b[0] / 1e3, "L_n", b[4], "t", t, "M", Math.Abs(b[2]) / 1e6, "L", b[3], "I_n", b[5]), y = s("tau_n = 1000*V/(L_n*t)", "N/mm²", "", b[7], "V", Math.Abs(b[1]) / 1e3, "L_n", b[4], "t", t); s("eta = sqrt((sigma_n*gamma_M2/(0.9*f_u))^2 + (sqrt(3)*tau_n*gamma_M2/f_u)^2)", "", "γ_M2 1.25", ub, "sigma_n", x, "tau_n", y, "gamma_M2", g2, "f_u", fu); });
        }
    }
}
