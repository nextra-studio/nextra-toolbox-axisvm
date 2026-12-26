using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>One screw through the cut, mm in the plane of the joint: from its head over the cut to its point. Way: 1 when it runs towards the inner corner on its way into the second member.</summary>
    public sealed class ButtScrew { public double[] Cut, Head, Point; public double S, L1, L2, In1, In2, Eps1, Eps2; public int Row, Way; }

    /// <summary>Two members that meet at a cut. N: square to the cut, towards the first member; B: in the cut, towards the inner corner of the joint. T, W: axis of a member away from the joint and square to it.</summary>
    public sealed class ButtLayout
    {
        public double[] N, B; public double[][] T = new double[2][], W = new double[2][]; public double[] Beta = new double[2], Face = new double[2]; public double Length, Wide, Lean; public List<ButtScrew> Screws = new List<ButtScrew>();
        private static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1]; }
        private static double[] Go(double[] p, double[] d, double t) { return new[] { p[0] + d[0] * t, p[1] + d[1] * t }; }

        /// <summary>The cut and the members, without screws.</summary>
        public static ButtLayout Cut(JointInput q)
        {
            List<JointLayer> L = q.Layers; if (L == null || L.Count != 2) throw new ArgumentException("An angled butt joint has exactly two members."); if (L.Any(l => l.Through)) throw new ArgumentException("Both members have to end at the joint. For one that runs through, take screws at an angle or steel plates."); ButtLayout o = new ButtLayout();
            for (int i = 0; i < 2; i++) { double a = L[i].Angle * Math.PI / 180; o.T[i] = new[] { Math.Cos(a), Math.Sin(a) }; o.W[i] = new[] { -Math.Sin(a), Math.Cos(a) }; }
            double c = Dot(o.T[0], o.T[1]); if (c > Math.Cos(29.9 * Math.PI / 180)) throw new ArgumentException("There are less than 30° between the members.");
            if (q.Plumb) { if (Math.Abs(o.T[0][0]) < 0.17 || o.T[0][0] * o.T[1][0] >= 0) throw new ArgumentException("An upright cut needs one member on each side of it. Cut along the bisector."); o.N = new double[] { Math.Sign(o.T[0][0]), 0 }; }
            else { double x = o.T[0][0] - o.T[1][0], z = o.T[0][1] - o.T[1][1], l = Math.Sqrt(x * x + z * z); o.N = new[] { x / l, z / l }; }
            o.B = new[] { -o.N[1], o.N[0] }; double inner = o.B[0] * (o.T[0][0] + o.T[1][0]) + o.B[1] * (o.T[0][1] + o.T[1][1]); if (Math.Abs(inner) < 1e-6 ? o.B[1] > 1e-9 || Math.Abs(o.B[1]) < 1e-9 && o.B[0] < 0 : inner < 0) o.B = new[] { -o.B[0], -o.B[1] };   // in line: down
            for (int i = 0; i < 2; i++) { double cos = Math.Abs(Dot(o.T[i], o.N)); o.Beta[i] = Math.Acos(Math.Min(1, cos)) * 180 / Math.PI; if (o.Beta[i] > 75.01) throw new ArgumentException(L[i].Name + " is cut too flat, at " + (90 - o.Beta[i]).ToString("0") + "° to its grain."); o.Face[i] = L[i].M.H / cos; }
            o.Length = o.Face.Min(); o.Wide = L.Min(l => l.M.B); return o;
        }

        public static ButtLayout Of(JointInput q)
        {
            ButtLayout o = Cut(q); Fastener p = q.First; if (p == null || !p.Screw) throw new ArgumentException("Choose a screw."); bool straight = q.Layout == ScrewLayout.Straight; if (!straight && !(q.Angle >= 30 && q.Angle < 85)) throw new ArgumentException("The screws have to stand at 30° to 85° to the cut."); if (q.Rows < 1 || q.Columns < 1) throw new ArgumentException("There has to be at least one screw.");
            o.Lean = straight ? 0 : 90 - q.Angle; double si = Math.Sin(o.Lean * Math.PI / 180), co = Math.Cos(o.Lean * Math.PI / 180), thread = double.IsNaN(p.LThread) ? p.L : p.LThread;
            foreach (int way in straight ? new[] { 1 } : q.Layout == ScrewLayout.Crossed ? new[] { 1, -1 } : new[] { q.Reverse ? -1 : 1 }) for (int k = 0; k < q.Rows; k++)
            {
                double s = q.Shift + (k - (q.Rows - 1) / 2.0) * q.A1; double[] d = { -co * o.N[0] + way * si * o.B[0], -co * o.N[1] + way * si * o.B[1] }; ButtScrew w = new ButtScrew { S = s, Row = k, Way = way, Cut = new[] { o.B[0] * s, o.B[1] * s } };
                if (Math.Abs(s) > o.Length / 2) throw new ArgumentException("The screws do not all go through the cut, which is " + o.Length.ToString("0") + " mm long."); Func<int, double> eps = i => Math.Acos(Math.Min(1, Math.Abs(Dot(d, o.T[i])))) * 180 / Math.PI; w.Eps1 = eps(0); w.Eps2 = eps(1);
                for (int i = 0; i < 2; i++) if ((i == 0 ? w.Eps1 : w.Eps2) < 30 - 1e-6) throw new ArgumentException("The screws stand at only " + (i == 0 ? w.Eps1 : w.Eps2).ToString("0") + "° to the grain of " + q.Layers[i].Name + "; the rules start at 30°. Turn them against the cut" + (straight ? ": choose crossed pairs or screws at an angle." : "."));
                double slope = -Dot(d, o.W[0]), at = Dot(w.Cut, o.W[0]); w.L1 = (Math.Sign(slope) * q.Layers[0].M.H / 2 - at) / slope; w.L2 = p.L - w.L1; if (w.L2 <= 0) throw new ArgumentException(p.Id + " does not reach the second member: it lies " + w.L1.ToString("0") + " mm in the first one."); w.In2 = Math.Min(thread, w.L2); w.In1 = Math.Max(0, thread - w.L2); w.Head = Go(w.Cut, d, -w.L1); w.Point = Go(w.Cut, d, w.L2); o.Screws.Add(w);
            }
            return o;
        }

        /// <summary>From the middle of the thread to the slanting end of a member, along its grain.</summary>
        public double ToEnd(ButtScrew w, int member) { return (member == 0 ? w.In1 / 2 : w.L2 - w.In2 / 2) * Math.Cos(Lean * Math.PI / 180) / Math.Cos(Beta[member] * Math.PI / 180); }
        /// <summary>Wood around the point, square to the grain of the second member.</summary>
        public double Cover(ButtScrew w, double depth) { return depth / 2 - Math.Abs(Dot(w.Point, W[1])); }
        /// <summary>From the edge a force across the grain points to, to the far end of the thread.</summary>
        public double Reach(int member, double sign, double depth, double tip)
        {
            return Screws.Max(w => { double a = Dot(w.Cut, W[member]), all = member == 0 ? w.L1 : w.L2, part = member == 0 ? w.In1 : Math.Max(0, w.L2 - tip), b = a + (Dot(member == 0 ? w.Head : w.Point, W[member]) - a) * (all > 0 ? part / all : 0); return depth / 2 - Math.Min(sign * a, sign * b); });
        }
        public double Along(double[] f) { return Dot(f, B); }
        public double Square(double[] f) { return Dot(f, N); }
        public double Across(double[] f, int member) { return Dot(f, W[member]); }
        /// <summary>1 when a force towards the first member at a place S above 0 turns from x to z.</summary>
        public double Turn { get { return B[0] * N[1] - B[1] * N[0] > 0 ? 1 : -1; } }
    }

    public static partial class JointDesign
    {
        /// <summary>
        /// Two members end to end at an angle. The cut takes pressure where it is pressed and nothing else: friction is not counted. The screws take the force along the cut and what pulls the members apart.
        /// Statics on the cut, every row of screws with its own lengths. A moment is taken by the place of the pressure, or by the rows of screws as long as all of them stay pulled.
        /// </summary>
        private static void Butt(JointInput input, JointForce f, double k, double kc, JointResult r)
        {
            List<JointLayer> L = input.Layers; ButtLayout o = ButtLayout.Of(input); r.Butt = o; if (f.Layers == null || f.Layers.Count != 2) throw new ArgumentException("Every member needs its force."); foreach (JointLayer l in L) if (double.IsNaN(l.M.RhoK)) throw new ArgumentException("The material of " + l.Name + " has no density ρ_k.");
            JointInput q = input.Copy(); q.A = L[0].M; q.B = L[1].M; JointMember a = q.A, b = q.B; Fastener p = q.First; bool straight = q.Layout == ScrewLayout.Straight, crossed = q.Layout == ScrewLayout.Crossed; int n = q.Rows * q.Columns; double si = Math.Sin(o.Lean * Math.PI / 180), co = Math.Cos(o.Lean * Math.PI / 180);
            if (!r.New && double.IsNaN(p.Fax) && double.IsNaN(p.DInner)) throw new ArgumentException(p.Id + ": the list has neither f_ax,k nor a core diameter for this screw.");
            double arm = o.Length / 2e3, most = f.Layers.Max(x => Math.Sqrt(x[0] * x[0] + x[1] * x[1])), top = Math.Max(most, f.Layers.Max(x => Math.Abs(At(x, 2))) / arm); double[] rest = { f.Layers.Sum(x => x[0]), f.Layers.Sum(x => x[1]), f.Layers.Sum(x => At(x, 2)) }; double off = Math.Max(Math.Sqrt(rest[0] * rest[0] + rest[1] * rest[1]), Math.Abs(rest[2]) / arm); Action<double, double> pins = (one, two) => ButtPins(q, o, r, one, two);
            if (off > Math.Max(0.02 * top, 0.05)) { Add(r, "Balance of the forces", "statics", "kN", off, double.NaN, "The two members have to hold each other: their forces and moments do not add up to zero. A third member, a support or a load acts at this joint. Steel plates can take more members.", false); pins(double.NaN, double.NaN); ButtDistances(q, o, r); return; }
            if (Math.Abs(f.Twist) > Math.Max(0.05 * Math.Abs(At(f.Layers[0], 2)), 0.05 * top * arm + 0.02)) Add(r, "Moment out of the plane of the joint", "", "kNm", Math.Abs(f.Twist), double.NaN, "The joint bends or twists out of its plane. That is not checked.", false);

            // what the first member puts on the second at the cut, N and Nmm; pull above 0 opens it
            double pull = o.Square(f.Layers[0]) * 1e3, V = o.Along(f.Layers[0]) * 1e3, M = o.Turn * At(f.Layers[0], 2) * 1e6, s0 = q.Shift, shear = Math.Abs(V), side = Math.Abs(f.Side) * 1e3; bool pulls = pull > 1; if (!pulls) pull = Math.Min(0, pull); if (shear < 1) shear = 0;
            double[] tensions = new double[q.Rows], presses = new double[q.Rows]; double held = 0; bool contact = !pulls, open = false; int pulledWay = V > 0 ? -1 : 1;   // held: what the screws press the cut together with
            double spread = Line(q.Rows, q.A1).Sum(x => x * x) * q.Columns; Func<int, double> own = row => pull / n + (spread > 0 ? (M - pull * s0) * (row - (q.Rows - 1) / 2.0) * q.A1 / spread : 0); double small = Math.Max(0.02 * o.Length * Math.Max(Math.Abs(pull), shear), 1e4), squeeze = crossed ? Pressed(r, q, Math.Min(a.RhoK, b.RhoK), o.Screws.Min(w => Math.Min(w.Eps1, w.Eps2))) : 0;
            Func<bool> rows = () => { bool fits = q.Rows > 1 ? Enumerable.Range(0, q.Rows).All(i => own(i) >= -1) : Math.Abs(M - pull * s0) <= small; if (!fits) { open = true; Add(r, "Moment in the joint", "statics", "kNm", Math.Abs(M) / 1e6, double.NaN, "The members pull apart and turn: some screws would be pressed and the cut opens. Use steel plates, or move the screws.", false); } return fits; };
            string turned = "The screws are pushed out by this force. Turn them the other way, or use crossed pairs.";
            if (straight) { if (pulls && rows()) for (int i = 0; i < q.Rows; i++) tensions[i] = Math.Max(0, own(i)); }
            else if (!crossed)
            {
                double t = shear / si; if (shear > 0 && o.Screws[0].Way != pulledWay) { open = true; Add(r, "Force along the cut", "statics", "kN", shear / 1e3, double.NaN, turned, false); } else { for (int i = 0; i < q.Rows; i++) tensions[i] = t / n; held = t * co; contact = true; if (held < pull - 1) { open = true; Add(r, "Joint opens", "statics", "kN", pull / 1e3, double.NaN, "The members pull apart more than the screws press them together. Use crossed pairs, or steel plates.", false); } }
            }
            else
            {
                bool both = pulls && Enumerable.Range(0, q.Rows).All(i => shear / (2 * si * n) <= own(i) / (2 * co) + 1e-6);
                if (squeeze > 0 || both || shear <= 0) { if (!pulls) for (int i = 0; i < q.Rows; i++) tensions[i] = presses[i] = shear / (2 * si * n); else if (rows()) for (int i = 0; i < q.Rows; i++) { tensions[i] = shear / (2 * si * n) + own(i) / (2 * co); presses[i] = shear / (2 * si * n) - own(i) / (2 * co); } }
                else { r.Notes.Add("The compression screws are not counted: enter what the approval of the screw gives for them."); double t = shear / si; for (int i = 0; i < q.Rows; i++) tensions[i] = t / n; held = t * co; contact = true; if (held < pull - 1) { open = true; Add(r, "Joint opens", "statics", "kN", pull / 1e3, double.NaN, "The members pull apart more than the screws press them together. Enter a compression value for the crossed pairs.", false); } }
            }
            double N = contact ? Math.Max(0, held - pull) : 0;
            if (contact && !open)
            {
                double place = N > 1 ? (held * s0 - M) / N : 0, e = Math.Abs(place), l = o.Length, w = o.Wide; if (N <= 1 ? Math.Abs(M) > small : e > 0.45 * l) { open = true; Add(r, "Moment in the joint", "statics", "kNm", Math.Abs(M) / 1e6, double.NaN, "The pressure in the cut cannot take this moment: it would lie outside the wood. Use steel plates at any angle.", false); }
                else if (N > 1)
                {
                    double part = e <= l / 6 ? l : 3 * (l / 2 - e), peak = e <= l / 6 ? N / (w * l) * (1 + 6 * e / l) : 2 * N / (w * part); if (e > l / 6) r.Notes.Add("The cut is pressed over " + part.ToString("0") + " of " + l.ToString("0") + " mm only; the rest opens under the moment.");
                    for (int i = 0; i < 2; i++)
                    {
                        JointMember m = L[i].M; double beta = o.Beta[i], fc = r.New ? Slanted(m, beta, 1) : AtAngle(m.Fc, m.Fc90, beta), rd = fc * k / m.GammaM; double gm = m.GammaM; Action<WorkStep> angle = r.New ? (Action<WorkStep>)(s => SlantedSteps(s, m, beta, 1)) : AngleWork(m.Fc, m.Fc90, beta);
                        Add(r, L[i].Name + ": pressure in the cut, N/mm²", C(r, "(6.16)", m.Lvl ? "(8.20)" : "(8.19)") + " at " + beta.ToString("0") + "°", "N/mm²", peak, rd, double.IsNaN(m.Fc) || double.IsNaN(m.Fc90) || r.New && m.Lvl && double.IsNaN(m.Fv) ? "The material has no f_c,0,k or f_c,90,k." : "", false, s =>
                        {
                            double c = s("N_c = F_s - p", "N", "statics: pressure in the cut; p above 0 pulls, F_s of the screws", N, "F_s", held, "p", pull); if (e > 1e-6) s("e = abs(F_s*s_0 - M)/N_c", "mm", "where it lies, from the middle", e, "F_s", held, "s_0", s0, "M", M, "N_c", c);
                            if (e <= l / 6) s("sigma_c = N_c/(b*l)*(1 + 6*e/l)", "N/mm²", "linear", peak, "N_c", c, "b", w, "l", l, "e", e); else s("sigma_c = 2*N_c/(3*b*(l/2 - e))", "N/mm²", "linear, part of the cut open", peak, "N_c", c, "b", w, "l", l, "e", e);
                            angle(s); s("f_c.alpha.d = f_c.alpha.k*k_mod/gamma_M", "N/mm²", C(r, "(2.14)", ""), rd, "f_c.alpha.k", fc, "k_mod", r.Kmod, "gamma_M", gm);
                        });
                    }
                }
            }
            ButtScrews(q, o, r, tensions, presses, squeeze, pull, V, M, pulledWay, side, held > 0, open, k, kc); ButtDistances(q, o, r);

            // across the grain of each member: only what the screws bring
            double across = held > 0 ? held : Math.Max(0, pull); for (int i = 0; i < 2 && !open; i++)
            {
                JointMember m = L[i].M; double x = o.N[0] * across + o.B[0] * V, z = o.N[1] * across + o.B[1] * V, w = o.Across(new[] { x, z }, i) * (i == 0 ? -1 : 1), thread = o.Screws.Max(u => i == 0 ? u.In1 : Used(r, p, u.In2, true)), wide = r.New ? Math.Min(m.B, 2 * thread * Math.Tan(Math.PI / 12)) : m.B; Split(r, L[i].Name, w, wide, m.H, o.Reach(i, Math.Sign(w), m.H, r.New ? p.D : 0), kc, m, o.Screws.Min(u => o.ToEnd(u, i)));
            }
            if (Math.Abs(o.Face[0] - o.Face[1]) > 1) r.Notes.Add("The cuts are " + o.Face[0].ToString("0") + " and " + o.Face[1].ToString("0") + " mm long; only the common " + o.Length.ToString("0") + " mm in the middle are pressed. The shear beside it in the deeper member is not checked.");
            r.Notes.Add("Angled butt joint: the axes meet in the middle of the cut. Friction in the cut is not counted. Not checked: buckling and bending of the members, and the gap that shrinkage opens."); Assumed(q, r);
        }

        /// <summary>The screws of the cut along and across their axis.</summary>
        private static void ButtScrews(JointInput q, ButtLayout o, JointResult r, double[] tensions, double[] presses, double squeeze, double pull, double V, double M, int way, double side, bool alone, bool open, double k, double kc)
        {
            JointMember a = q.A, b = q.B; Fastener p = q.First; int n = q.Rows * q.Columns; bool straight = q.Layout == ScrewLayout.Straight, crossed = q.Layout == ScrewLayout.Crossed, headed = !double.IsNaN(p.LThread) && p.LThread < p.L - 1; double shear = Math.Abs(V) < 1 ? 0 : Math.Abs(V), share = Many(r, p, n, true) / n, tens = Tension(r, p), onHead = headed ? HeadOn(r, p, a) : double.NaN; string some = ", n_ef " + (share * n).ToString("0.0", CultureInfo.InvariantCulture) + " of " + n;
            Func<ButtScrew, double> first = w => { double h = w.In1 > 0 ? Hold(r, p, w.In1, a.RhoK, w.Eps1, false) : 0; return double.IsNaN(onHead) ? h : Math.Max(h, onHead); }, second = w => Hold(r, p, w.In2, b.RhoK, w.Eps2, true); Func<ButtScrew, double> wood = w => r.New && !double.IsNaN(tens) ? Math.Min(tens, Math.Min(first(w), second(w))) : Math.Min(first(w), second(w));
            Action<WorkStep, ButtScrew, int, double> force = (s, w, part, was) =>
            {
                double x = (w.Row - (q.Rows - 1) / 2.0) * q.A1, sum = Line(q.Rows, q.A1).Sum(v => v * v) * q.Columns, P = double.NaN; bool many = q.Rows > 1 && Math.Abs(M - pull * q.Shift) > 1; if (!alone && pull > 0) P = many ? s("p_1 = p/n + (M - p*s_0)*x_r/x_sum", "N", "pull on this screw or pair, by its place in the cut; x_sum: all x_r² added", Open, "p", pull, "n", n, "M", M, "s_0", q.Shift, "x_r", x, "x_sum", sum) : s("p_1 = p/n", "N", "pull on each screw or pair", Open, "p", pull, "n", n); if (double.IsNaN(P)) P = 0;
                if (straight) s("T_Ed = p_1/1000", "kN", "", was, "p_1", P); else if (alone) s("T_Ed = V/(n*sin(omega*pi/180)*1000)", "kN", "ω between screw and the square to the cut", was, "V", shear, "n", n, "omega", o.Lean); else s((part == 1 ? "C_Ed" : "T_Ed") + " = (" + (part == 2 ? "-" : "") + "V/(2*n*sin(omega*pi/180)) " + (part == 1 ? "-" : "+") + " p_1/(2*cos(omega*pi/180)))/1000", "kN", "crossed pair; ω between screw and the square to the cut", was, "V", shear, "n", n, "omega", o.Lean, "p_1", P);
            };
            Func<ButtScrew, int, double, Action<WorkStep>> hold = (w, part, was) => s =>
            {
                bool pressed = part == 1; force(s, w, part, (part == 0 ? tensions : presses)[w.Row] / (part == 2 ? -1e3 : 1e3)); if (pressed && q.Compression <= 0) PressedSteps(s, r, q, Math.Min(a.RhoK, b.RhoK), o.Screws.Min(v => Math.Min(v.Eps1, v.Eps2))); double h1 = w.In1 > 0 ? HoldSteps(s, "F_ax.1", r, p, w.In1, a.RhoK, w.Eps1, "first member") : 0, h = double.IsNaN(onHead) ? 0 : PullSteps(s, "F_ax.h", r, p, a.RhoK, a.Fc90, a.Lvl), h2 = HoldSteps(s, "F_ax.2", r, p, Used(r, p, w.In2, true), b.RhoK, w.Eps2, "second member"); string one = double.IsNaN(onHead) ? "F_ax.1" : w.In1 > 0 ? "max(F_ax.1, F_ax.h)" : "F_ax.h", limit = pressed ? q.Compression > 0 ? "F_c.decl" : "F_c.d" : null; double each = pressed ? Math.Min(Math.Min(first(w), second(w)), squeeze) : part == 2 && !double.IsNaN(tens) ? Math.Min(tens, wood(w)) : wood(w);
                if (r.New) Least(s, r, p, "min(" + one + ", F_ax.2)", new object[] { "F_ax.1", h1, "F_ax.h", h, "F_ax.2", h2 }, each, limit, squeeze); double rk = r.New ? each : s("F_ax.Rk = min(" + one + ", F_ax.2" + (limit == null ? "" : ", " + limit) + ")", "N", limit == null ? "" : "declared compression", each, "F_ax.1", h1, "F_ax.h", h, "F_ax.2", h2, limit ?? "F_x", squeeze), ne = ManySteps(s, r, p, n, true); Down(s, r, "F_Rd", "n_ef/n*", r.New ? "F_ax.d" : "F_ax.Rk", rk, was, "per screw", "n_ef", ne, "n", n);
            };
            double use = 0, press = double.NaN, lateral = double.NaN; ButtScrew worst = o.Screws.Where(w => crossed ? w.Way == way : true).OrderByDescending(w => tensions[w.Row] / Math.Max(1e-9, wood(w))).ThenBy(w => wood(w)).First(); double T = tensions[worst.Row], C1 = presses.Max();
            if (T > 1 || !straight && !open) { double rd = wood(worst) * share * kc / 1e3, steel = tens * share * kc / 1e3; bool none = first(worst) <= 0; Add(r, "Screw in tension: out of the wood", C(r, "(8.40a)", "(11.1)") + some, "kN", T / 1e3, none ? double.NaN : rd, none ? "There is no thread in the first member and no head value." : "", false, hold(worst, 0, rd)); double Tm = tensions.Max(); int row = Array.IndexOf(tensions, Tm); ButtScrew hard = o.Screws.First(w => w.Row == row && (!crossed || w.Way == way)); Add(r, "Screw in tension: steel", C(r, "(8.40c)", "(11.4), γ_M2"), "kN", Tm / 1e3, steel, double.IsNaN(steel) ? "The list has no f_tens,k for " + p.Id + "." : "", false, SteelWork(r, s => force(s, hard, 0, Tm / 1e3), p, n, steel, true)); use = none ? 0 : Math.Max(T / 1e3 / rd, double.IsNaN(steel) ? 0 : Tm / 1e3 / steel); }
            if (C1 > 1 && crossed) { Func<ButtScrew, double> each = w => Math.Min(Math.Min(first(w), second(w)), squeeze); ButtScrew hard = o.Screws.Where(w => w.Way != way).OrderByDescending(w => presses[w.Row] / Math.Max(1e-9, each(w))).First(); double rd = each(hard) * share * kc / 1e3; Add(r, "Screw in compression", q.Compression > 0 ? "declared" : "(11.2), buckling (11.5)", "kN", presses[hard.Row] / 1e3, rd, "", false, hold(hard, 1, rd)); press = presses[hard.Row] / 1e3 / rd; }
            if (crossed && presses.Min() < -1) { ButtScrew hard = o.Screws.Where(w => w.Way != way).OrderBy(w => presses[w.Row] / Math.Max(1e-9, wood(w))).First(); double rd = (double.IsNaN(tens) ? wood(hard) : Math.Min(tens, wood(hard))) * share * kc / 1e3; double other = -presses[hard.Row] / 1e3; Add(r, "Other screw of the pair in tension", C(r, "(8.40a)", "(11.1)") + some, "kN", other, first(hard) <= 0 ? double.NaN : rd, first(hard) <= 0 ? "There is no thread in the first member and no head value." : "", false, hold(hard, 2, rd)); if (double.IsNaN(press) || other / rd > press) press = other / rd; }
            if (straight && (shear > 0 || side > 1))
            {
                double load = Math.Sqrt(shear * shear + side * side), least = double.MaxValue, eta = 0; ShearInput hardIn = null; ShearResult hard = null; ButtScrew at = null; Func<double, double> soft = e => r.New ? 1 : 1 / (2.5 * Math.Pow(Math.Cos(e * Math.PI / 180), 2) + Math.Pow(Math.Sin(e * Math.PI / 180), 2));
                foreach (ButtScrew w in o.Screws)
                {
                    double rope = Math.Min(first(w), second(w)); if (!double.IsNaN(tens)) rope = Math.Min(rope, tens); ShearInput i = new ShearInput { New = r.New, Lvl1 = a.Lvl, Lvl2 = b.Lvl, Joint = ShearJoint.TimberTimber, Kind = FastenerKind.Screw, D = Dia(r, p), T1 = w.L1, T2 = w.L2, Rho1 = a.RhoK * soft(w.Eps1), Rho2 = b.RhoK * soft(w.Eps2), Angle1 = 90, Angle2 = 90, Eps1 = w.Eps1, Eps2 = w.Eps2, Fu = Fu(p), My = Bend(r, p), Predrilled = q.Predrilled1, FaxRk = r.New && T > 1 ? 0 : rope }; ShearResult v = ConnectionMath.Shear(i); if (v.Rk < least) { least = v.Rk; hardIn = i; hard = v; at = w; }
                }
                double lone = Lone(r, p, n), rd = n * lone * least * kc / 1e3; eta = load / 1e3 / rd;
                Add(r, "Screws across: force along the cut", C(r, "(8.6)", "(11.13)") + ", mode " + hard.Mode, "kN", load / 1e3, rd, "", false, s =>
                {
                    if (side > 1) s("F_Ed = sqrt(V^2 + H^2)/1000", "kN", "with the force out of the plane", load / 1e3, "V", shear, "H", side); if (!r.New) { s("rho_k.1.red = rho_k/(2.5*cos(epsilon*pi/180)^2 + sin(epsilon*pi/180)^2)", "kg/m³", "as in approvals: embedment at an angle to the grain, first member", hardIn.Rho1, "rho_k", a.RhoK, "epsilon", at.Eps1); s("rho_k.2.red = rho_k/(2.5*cos(epsilon*pi/180)^2 + sin(epsilon*pi/180)^2)", "kg/m³", "second member", hardIn.Rho2, "rho_k", b.RhoK, "epsilon", at.Eps2); }
                    Action<WorkStep> rope = hardIn.FaxRk > 0 ? (Action<WorkStep>)(s1 => { double h1 = at.In1 > 0 ? HoldSteps(s1, "F_ax.1", r, p, at.In1, a.RhoK, at.Eps1, "first member") : 0, h = double.IsNaN(onHead) ? 0 : PullSteps(s1, "F_ax.h", r, p, a.RhoK, a.Fc90, a.Lvl), h2 = HoldSteps(s1, "F_ax.2", r, p, Used(r, p, at.In2, true), b.RhoK, at.Eps2, "second member"); string one = double.IsNaN(onHead) ? "F_ax.1" : at.In1 > 0 ? "max(F_ax.1, F_ax.h)" : "F_ax.h"; Least(s1, r, p, "min(" + one + ", F_ax.2)", new object[] { "F_ax.1", h1, "F_ax.h", h, "F_ax.2", h2 }, hardIn.FaxRk, null, 0); }) : null;
                    double each = ShearSteps(s, r, p, hardIn, rope); Down(s, r, "F_v.Rd", (lone < 1 ? "k_1*" : "") + "n*", "F_v.Rk", each, rd, lone < 1 ? "k_1: a single one, 11.3.9.1(3)" : "", "k_1", lone, "n", n);
                });
                lateral = eta; if (T > 1) { double pw = Power(r, p, hard.Mode), sum = Sum(use, eta, pw), one = use; Add(r, "Screws: pull and force along the cut", Rule(r, pw), "", sum, 1, "", false, SumWork(one, eta, pw, sum, Rule(r, pw))); lateral = Math.Max(sum, Math.Max(use, eta)); } use = Math.Max(use, lateral);
            }
            else if (!straight && side > 1) { ButtScrew soft = o.Screws.OrderBy(w => Math.Min(w.Eps1, w.Eps2)).First(); double axial = Math.Max(use, double.IsNaN(press) ? 0 : press), both = SideShear(r, q, "Screws: force out of the plane", side, n * (crossed ? 2 : 1), o.Screws.Min(w => w.L1), o.Screws.Min(w => w.L2), soft.Eps1, soft.Eps2, axial, kc); use = Math.Max(use, both); }
            ButtPins(q, o, r, open ? double.NaN : use, open ? double.NaN : press);
        }

        private static void ButtPins(JointInput q, ButtLayout o, JointResult r, double pulled, double pressed)
        {
            Fastener p = q.First; bool crossed = q.Layout == ScrewLayout.Crossed; foreach (ButtScrew w in o.Screws) foreach (double y in Line(q.Columns, q.A2)) { double at = y + (crossed ? w.Way * 0.75 * p.D : 0); r.Pins.Add(new JointPin { P = new[] { w.Head[0], at, w.Head[1] }, Q = new[] { w.Point[0], at, w.Point[1] }, D = p.D, Head = Head(p), Use = crossed && w.Way < 0 && !double.IsNaN(pressed) ? pressed : pulled }); }
        }

        private static void ButtDistances(JointInput q, ButtLayout o, JointResult r)
        {
            Fastener p = q.First; JointMember a = q.Layers[0].M, b = q.Layers[1].M; bool straight = q.Layout == ScrewLayout.Straight, crossed = q.Layout == ScrewLayout.Crossed; double co = Math.Cos(o.Lean * Math.PI / 180); string tab = C(r, "Table 8.6", "Table 11.22"); double[] gap = Pull(r, p, q.Predrilled1, q.Rows > 1 ? q.A1 * co : 0); JointSpacing sp = Gaps(r, p, Math.Max(a.RhoK, b.RhoK), 0, q.Predrilled1, a.Lvl || b.Lvl, false); string both = straight ? tab + C(r, ", 8.2, 8.4", ", 11.16") : tab;
            if (q.Rows > 1) Add(r, "Between the rows, a1" + (straight ? "" : ", square to the screws"), both, "mm", straight ? Math.Max(gap[0], sp.Along) : gap[0], q.A1 * co, "", true); if (q.Columns > 1) Add(r, "Beside each other, a2", both, "mm", straight ? Math.Max(gap[1], sp.Across) : gap[1], q.A2, "", true); Add(r, "To the side, a2,CG", both, "mm", straight ? Math.Max(gap[2], sp.EdgeFree) : gap[2], (o.Wide - (q.Columns - 1) * q.A2) / 2 - (crossed ? 0.75 * p.D : 0), "", true);
            for (int i = 0; i < 2; i++) Add(r, q.Layers[i].Name + ": thread to the slanting end, a1,CG", q.EndFactor == 10 ? tab : "as entered, " + q.EndFactor.ToString("0.#") + " d", "mm", q.EndFactor * p.D, o.Screws.Min(w => o.ToEnd(w, i)), "Measured from the middle of the thread, along the grain.", true);
            Add(r, "Thread at the point", C(r, "8.7.2(3)", "Table 11.15"), "mm", 6 * p.D, o.Screws.Min(w => w.In2), "", true); Add(r, q.Layers[1].Name + ": wood around the point", "point 4 d inside", "mm", 4 * p.D, Math.Max(0, o.Screws.Min(w => o.Cover(w, b.H))), "", true); Add(r, "Width of the joint", C(r, tab, "Table 11.15"), "mm", 12 * p.D, o.Wide, "", true);
        }
    }
}
