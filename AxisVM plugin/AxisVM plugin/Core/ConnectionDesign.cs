using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    public enum JointKind { InclinedScrews, PlateInside, Angles, OnTop, SideBySide, HoldDown, Splice, Hanger, Tenon, Step, Bolts, SplicePlates, SpliceBoards, EndGrain, Along, Plates, Butt, Base }

    /// <summary>A timber member at a joint, mm, N/mm², kg/m³. NaN where nothing is known.</summary>
    public sealed class JointMember
    {
        public string Name = "", Material = ""; public bool Upright, Glulam;
        /// <summary>Of the member that brings the load: width and depth. Of the receiving one: its size along the axis of the other member (Into) and across it (Face: depth of a beam, width of a post).</summary>
        public double B, H; public double Into { get { return B; } } public double Face { get { return H; } }
        public double RhoK = double.NaN, RhoMean = double.NaN, Fv = double.NaN, Fc90 = double.NaN, Fc = double.NaN, Ft = double.NaN, Fm = double.NaN, Length = double.NaN; public bool Lvl;
        public double GammaM { get { return Lvl ? 1.2 : Glulam ? 1.25 : 1.3; } }
        public JointMember Copy() { return (JointMember)MemberwiseClone(); }
    }

    /// <summary>Design force the first member brings, kN. N above 0: tension in it. V above 0: it presses down on the receiving member.</summary>
    public sealed class JointForce { public string Name = ""; public double N, V, Side, Twist, Moment; public LoadDuration Duration = LoadDuration.MediumTerm; /// <summary>Through bolts: what every member brings to them, x and z in the plane of the joint, kN.</summary>
        public List<double[]> Layers; /// <summary>Steel plates: Layers has a third value, the moment at the joint point, kNm, from x to z. Back: the same three of the piece behind the joint of the member that runs through; null: not known.</summary>
        public double[] Back; }

    public sealed class JointInput
    {
        /// <summary>The second generation unless the older one is chosen.</summary>
        public Edition Edition; public bool New { get { return Edition == Edition.Ec2025; } }
        public JointKind Kind; public JointMember A, B; public int ServiceClass = 1; public double GammaM = 1.3;
        /// <summary>Fasteners in the first member (or through both); those of a steel part in the receiving member.</summary>
        public Fastener First, Second; public bool Predrilled1, Predrilled2;
        /// <summary>Rows lie above each other, columns follow the axis of the first member. Of the second group: columns beside each other on the face.</summary>
        public int Rows = 2, Columns = 2, Rows2 = 3, Columns2 = 2; public double A1 = 80, A2 = 60, A3 = 100, Up2 = 60, Side2 = 80;
        public double Steel = 6, Gap = 10;
        /// <summary>Inclined screws: angle to the axis of the first member; crossed pairs; compression of one screw as declared (N), 0: not counted.</summary>
        public double Angle = 45, Compression, EndFactor = 10; public bool Crossed;
        /// <summary>Beam on top: length it rests on, how far it goes on behind the support, notch at the support and from the reaction to its corner.</summary>
        public double Rest = 100, Behind, Notch, NotchTo = 60;
        /// <summary>Degrees: the first member rises away from the joint; it is turned in plan towards the rising end of the receiving one (0: square); the receiving member rises itself.</summary>
        public double Slope, Skew, Slope2;
        /// <summary>Step joint: angle between strut and receiving member, depth of the notches and length in front of them to the end, mm.</summary>
        public double Gamma = 45, Depth1 = 25, Front1 = 200, Depth2 = 30, Front2 = 350; public StepKind Step;
        /// <summary>Two members along each other: how the screws stand, over which length they act together (mm), side by side instead of on top of each other. A1 is the distance of the screws along the members.</summary>
        public ScrewLayout Layout = ScrewLayout.Inclined; public double Reach = 1500; public bool Side;
        /// <summary>Members on through bolts, the middle one first.</summary>
        public List<JointLayer> Layers;
        /// <summary>Steel plates that join the members of Layers: how many and where, their steel, from the holes to their edges along and across a member (0: the usual ones), and with two in slots the thickness of the outer pieces of wood (0: half of the middle one).</summary>
        public PlateSet Plates; public string SteelGrade = "S235"; public double E1, E2, Outer;
        /// <summary>Angled butt joint: an upright cut instead of the bisector; the screws moved towards the inner corner, mm; screws at an angle that run away from the inner corner instead of towards it.</summary>
        public bool Plumb, Reverse; public double Shift;
        /// <summary>Post base: the plates are on both sides instead of one in a slot; the post stands on the base plate, of which this much lies under it (0: all of the post), mm; what the foot takes in compression when it does not stand, kN.</summary>
        public bool Outside, Stands = true; public double FootB, FootH, DeclaredPress = double.NaN;
        /// <summary>Tenon, mm: its width, height and length, and what is cut away of the first member below it.</summary>
        public double TenonB = 60, TenonH = 80, TenonL = 40, Below = 60;
        /// <summary>Side by side: the receiving member on both sides.</summary>
        public bool Both;
        /// <summary>Hold-down: declared design tension of bracket and anchor; joist hanger: declared design load of the hanger itself, kN.</summary>
        public double Declared = double.NaN, DeclaredSide = double.NaN;
        /// <summary>Step joint: First holds the strut, square to the other member instead of square to the strut.</summary>
        public bool HoldUpright;
        /// <summary>Receiving member: from the joint to its end, and to the next joint of the same kind; NaN: far away. Alike: how many such joints follow each other.</summary>
        public double EndB = double.NaN, NextAt = double.NaN; public int Alike = 2;
        public JointInput Copy() { return (JointInput)MemberwiseClone(); }
    }

    /// <summary>A check of a joint. Distance: needed (Ed) against present (Rd) in mm.</summary>
    public sealed class JointRow { public CheckRow Row; public bool Distance; }

    /// <summary>One fastener for the picture, mm in the axes of the joint: x along the first member away from the joint, y sideways, z up. Use: its share of its resistance.</summary>
    public sealed class JointPin { public double[] P, Q; public double D, Head, Use = double.NaN; public bool Second, HeadBoth; }

    public sealed class JointResult
    {
        /// <summary>Through bolts: member, from y, to y in mm, from one side to the other.</summary>
        public List<double[]> Stack;
        public readonly List<JointRow> Rows = new List<JointRow>(); public readonly List<JointPin> Pins = new List<JointPin>(); public readonly List<string> Notes = new List<string>();
        public double Kser = double.NaN;
        /// <summary>Steel plates: where everything lies, and the rotational stiffness of two groups in a row, kNm/rad.</summary>
        public PlateLayout Layout; public double Turn = double.NaN; public ButtLayout Butt;
        /// <summary>k_mod and γ_M of the joint, for the report.</summary>
        public double Kmod = 1, GammaM = 1; public double Kc { get { return Kmod / GammaM; } }
        public bool New; public LoadDuration Duration; public double EndB = double.NaN, NextAt = double.NaN; public int Alike = 2;
        public double Eta { get { return Rows.Where(r => r.Row.Done).Select(r => r.Row.Eta).DefaultIfEmpty(double.NaN).Max(); } }
    }

    /// <summary>Smallest distances of Tables 8.2, 8.4 and 8.5: along, across, loaded and unloaded end, loaded and unloaded edge.</summary>
    public struct JointSpacing { public double Along, Across, EndLoaded, EndFree, EdgeLoaded, EdgeFree; }

    /// <summary>Joints of timber members by EN 1995-1-1:2004 + A1 + A2, built from <see cref="ConnectionMath"/>.</summary>
    public static partial class JointDesign
    {
        private static readonly double[] Dry = { 0.6, 0.7, 0.8, 0.9, 1.1 }, Wet = { 0.5, 0.55, 0.65, 0.7, 0.9 };
        public static double Kmod(int serviceClass, LoadDuration d) { return (serviceClass == 3 ? Wet : Dry)[(int)d]; }

        // ------------------------------------------------------------------ fasteners

        public static FastenerKind KindOf(Fastener f) { return f.Nail ? f.Shank == "smooth" ? FastenerKind.RoundNail : FastenerKind.RingNail : f.Screw ? FastenerKind.Screw : f.Type == "Bolt" ? FastenerKind.Bolt : FastenerKind.Dowel; }

        /// <summary>Diameter for embedment and bending: of a screw 1.1 times its core, 8.7.1(3).</summary>
        public static double Effective(Fastener f)
        {
            if (!f.Screw) return f.D; if (double.IsNaN(f.DInner)) throw new ArgumentException(f.Id + ": the list has no core diameter (d_inner) for this screw. Choose one with product values, or add it to fasteners.csv."); return 1.1 * f.DInner;
        }
        private static double Bending(Fastener f)
        {
            if (!double.IsNaN(f.My)) return f.My; if (double.IsNaN(f.Fu)) throw new ArgumentException(f.Id + ": the list has neither M_y,Rk nor f_u for it. Choose one with product values, or add them to fasteners.csv."); return ConnectionMath.YieldMoment(KindOf(f), Effective(f), f.Fu);
        }

        /// <summary>
        /// Characteristic resistance along the axis of one fastener, N, or NaN when there is no rule or no value for it: withdrawal from the member at the point,
        /// pull-through at the head (rhoHead NaN: the head bears on steel), tension of the steel.
        /// </summary>
        public static double Axial(JointResult r0, Fastener f, double pen, double thread, double rhoPoint, double angle, double rhoHead, double headThickness, double fc90, double steel, bool drilled = false, bool lvl = false)
        {
            if (r0.New) return Axial25(r0, f, pen, thread, rhoPoint, angle, rhoHead, headThickness, fc90, steel, drilled, lvl);
            bool onSteel = double.IsNaN(rhoHead);
            if (f.Nail)
            {
                bool smooth = f.Shank == "smooth"; double fax = !double.IsNaN(f.Fax) ? f.Fax : smooth ? 20e-6 * rhoPoint * rhoPoint : double.NaN, k = smooth ? pen >= 12 * f.D ? 1 : Math.Max(0, pen / (4 * f.D) - 2) : pen >= 8 * f.D ? 1 : Math.Max(0, pen / (2 * f.D) - 3), pull = fax * f.D * pen; if (onSteel) return k * pull;
                double fh = !double.IsNaN(f.Fhead) ? f.Fhead : smooth ? 70e-6 * rhoHead * rhoHead : double.NaN; return k * Math.Min(pull, (smooth ? fax * f.D * headThickness : 0) + fh * f.DHead * f.DHead);
            }
            if (f.Screw)
            {
                double ra = double.IsNaN(f.RhoA) ? 350 : f.RhoA, r; bool rule = f.D >= 6 && f.D <= 12 && f.DInner >= 0.6 * f.D && f.DInner <= 0.75 * f.D; if (angle < 30 - 1e-9 || pen < 6 * f.D || double.IsNaN(f.Fax) && !rule) return double.NaN; r = ConnectionMath.Withdrawal(f.D, f.DInner, thread, rhoPoint, angle, double.IsNaN(f.Fax) ? 0 : f.Fax, ra);
                if (!onSteel) { if (double.IsNaN(f.Fhead) || double.IsNaN(f.DHead)) return double.NaN; r = Math.Min(r, ConnectionMath.PullThrough(f.DHead, f.Fhead, rhoHead, ra)); } return double.IsNaN(f.Ftens) ? double.NaN : Math.Min(r, f.Ftens);
            }
            if (f.Type != "Bolt") return double.NaN; double area = StressArea(f.D), washer = onSteel ? Math.Min(12 * steel, 4 * f.D) : f.DHead; if (double.IsNaN(area) || double.IsNaN(f.Fu) || double.IsNaN(washer) || double.IsNaN(fc90)) return double.NaN;
            return Math.Min(0.9 * f.Fu * area, 3 * fc90 * Math.PI / 4 * (washer * washer - (f.D + 1) * (f.D + 1)));   // 8.5.2
        }
        /// <summary>Tensile stress area of ISO 898 coarse threads, mm².</summary>
        public static double StressArea(double d) { double[] m = { 8, 10, 12, 16, 20, 24, 30 }, a = { 36.6, 58, 84.3, 157, 245, 353, 561 }; int i = Array.IndexOf(m, d); return i < 0 ? double.NaN : a[i]; }

        /// <summary>Angle between force and grain in degrees, 0 to 180: 0 points at the end of the member. For edges and ends sine and cosine count without sign. A screw follows the nails while its effective diameter is 6 mm at most, 8.7.1(4), (5).</summary>
        public static JointSpacing Spacing(FastenerKind kind, double d, double rho, double angle, bool predrilled, double effective = double.NaN)
        {
            double a = angle * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a)); bool nail = kind == FastenerKind.RoundNail || kind == FastenerKind.SquareNail || kind == FastenerKind.RingNail || kind == FastenerKind.Screw && (double.IsNaN(effective) ? d : effective) <= 6; double[] f;
            if (nail && predrilled) f = new[] { 4 + c, 3 + s, 7 + 5 * c, 7, d < 5 ? 3 + 2 * s : 3 + 4 * s, 3 };
            else if (nail && rho <= 420) f = new[] { d < 5 ? 5 + 5 * c : 5 + 7 * c, 5, 10 + 5 * c, 10, d < 5 ? 5 + 2 * s : 5 + 5 * s, 5 };
            else if (nail) f = new[] { 7 + 8 * c, 7, 15 + 5 * c, 15, d < 5 ? 7 + 2 * s : 7 + 5 * s, 7 };
            else if (kind == FastenerKind.Dowel) { double end = Math.Max(7, 80 / d); f = new[] { 3 + 2 * c, 3, end, angle >= 90 && angle < 150 ? end * s : Math.Max(3.5, 40 / d), Math.Max(2 + 2 * s, 3), 3 }; }
            else f = new[] { 4 + c, 4, Math.Max(7, 80 / d), Math.Max(1 + 6 * s, 4), Math.Max(2 + 2 * s, 3), 3 };
            return new JointSpacing { Along = f[0] * d, Across = f[1] * d, EndLoaded = f[2] * d, EndFree = f[3] * d, EdgeLoaded = f[4] * d, EdgeFree = f[5] * d };
        }

        // ------------------------------------------------------------------ a group of fasteners in shear

        /// <summary>
        /// One flat group: places x, z (mm), the resultant on the first timber member at its centre (N, Nmm), and the grain of the members (false: along x).
        /// Every fastener takes its share by the rigid plate, the worst one is checked at its own angle, and every row along the grain with n_ef.
        /// </summary>
        private sealed partial class Group
        {
            public Fastener F; public bool Predrilled, Pulled; public ShearJoint Joint; public int Planes = 1; public double T1, T2, Steel, Fax; public JointMember M1, M2; public bool Up1, Up2; public List<double[]> At = new List<double[]>(); public double Fx, Fz, M;
            public double Pitch1, Pitch2;   // along the grain of the first and the second member
            public double[] X, Z, Use; public ShearResult Along1; public string Mode = "";

            /// <summary>Two plates in slots: the wood between them. Rotational stiffness, kNm/rad.</summary>
            public double Inner, Turn;

            private JointResult R;
            /// <summary>One shear plane. With two plates in slots the mean of the outer ones (steel in the middle of two pieces) and the inner ones (steel on both sides of a piece); the lowest mode of each, so that they go together in any case.</summary>
            private ShearResult Cap(ShearInput i) { ShearResult a = ConnectionMath.Shear(i); if (Inner <= 0) return a; ShearResult b = ConnectionMath.Shear(Between(i)); a.Rk = (a.Rk + b.Rk) / 2; a.Mode += " and " + b.Mode; return a; }
            private ShearInput Between(ShearInput i) { ShearInput b = i.Copy(); b.Joint = ShearJoint.SteelOutside; b.T1 = b.T2 = Inner; return b; }
            private ShearInput Input(double a1, double a2) { double d = Dia(R, F); JointMember one = M1 ?? M2, two = M2 ?? M1; return new ShearInput { New = R.New, Lvl1 = one.Lvl, Lvl2 = two.Lvl, Joint = Joint, Kind = KindOf(F), D = d, T1 = T1, T2 = T2, Rho1 = one.RhoK, Rho2 = two.RhoK, Angle1 = a1, Angle2 = a2, Steel = Steel, Fu = Fu(F), FaxRk = Fax, Predrilled = Predrilled, My = Bend(R, F) }; }
            private static double Angle(double x, double z, bool up) { double f = Math.Sqrt(x * x + z * z); return f < 1e-9 ? 0 : Math.Acos(Math.Min(1, Math.Abs(up ? z : x) / f)) * 180 / Math.PI; }

            public void Solve(double k, string who, JointResult r)
            {
                R = r; int n = At.Count; double cx = At.Average(p => p[0]), cz = At.Average(p => p[1]), polar = At.Sum(p => (p[0] - cx) * (p[0] - cx) + (p[1] - cz) * (p[1] - cz)); X = new double[n]; Z = new double[n]; Use = new double[n]; if (polar < 1 && Math.Abs(M) > 1) { Add(r, who + ": one fastener", "", "kN", Math.Abs(Fz) / 1e3, double.NaN, "One fastener cannot hold the joint against turning. Use two or more.", false); return; }
                double worst = -1, load = 0, res = 0; string mode = ""; int top = 0;
                for (int i = 0; i < n; i++)
                {
                    double dx = At[i][0] - cx, dz = At[i][1] - cz; X[i] = Fx / n - (polar > 0 ? M * dz / polar : 0); Z[i] = Fz / n + (polar > 0 ? M * dx / polar : 0); double f = Math.Sqrt(X[i] * X[i] + Z[i] * Z[i]);
                    ShearResult s = Cap(Input(Angle(X[i], Z[i], Up1), Angle(X[i], Z[i], Up2))); double rd = s.Rk * Planes * k * Lone(r, F, n); Use[i] = f / rd; if (Use[i] > worst) { worst = Use[i]; load = f; res = rd; mode = s.Mode; top = i; }
                }
                Mode = mode; Add(r, who + ": most loaded " + Word(F), JointDesign.C(r, "(8.6) to (8.13)", "(11.13)") + ", mode " + mode, "kN", load / 1e3, res / 1e3, "", false, WorstWork(top, cx, cz, polar, res, r));
                foreach (JointMember m in new[] { M1, M2 })
                {
                    if (m == null) continue; bool up = m == M1 ? Up1 : Up2; double pitch = m == M1 ? Pitch1 : Pitch2; var rows = Enumerable.Range(0, n).GroupBy(i => Math.Round(up ? At[i][0] : At[i][1], 3)).ToList(); int count = rows.Max(g => g.Count()); if (count < 2) continue; double most = rows.Max(g => g.Sum(i => Math.Abs(up ? Z[i] : X[i]))); if (most < 1) continue; int[] full = rows.First(g => g.Sum(i => Math.Abs(up ? Z[i] : X[i])) >= most).ToArray(); double flat1 = Angle(X[top], Z[top], Up1), flat2 = Angle(X[top], Z[top], Up2);
                    ShearInput row0 = Input(m == M1 ? 0 : Up1 == Up2 ? 0 : 90, m == M2 ? 0 : Up1 == Up2 ? 0 : 90); ShearResult s = Cap(row0); double ne;
                    try { ne = InRow(r, F, count, pitch, 0, Predrilled, LvlThick(M1, M2)); } catch (ArgumentException ex) { Add(r, who + ": row along the grain", JointDesign.C(r, "(8.17)", "Table 11.10"), "kN", most / 1e3, double.NaN, ex.Message, false); continue; }
                    Add(r, who + ": row along the grain" + (M1 != null && M2 != null ? " of the " + (m == M1 ? "first" : "receiving") + " member" : ""), JointDesign.C(r, "8.1.2", "11.3.5") + ", n_ef " + ne.ToString("0.00") + " of " + count, "kN", most / 1e3, ne * s.Rk * Planes * k / 1e3, "", false, RowWork(full, up, pitch, count, row0, most, ne * s.Rk * Planes * k, Math.Abs(flat1 - row0.Angle1) < 1e-6 && Math.Abs(flat2 - row0.Angle2) < 1e-6, r));
                }
            }

            /// <summary>Spacings in one member. From the outermost fasteners to its end (NaN: runs through) and to its edges, low and high.</summary>
            public void Distances(JointMember m, bool up, double sign, double end, double low, double high, double along, double across, bool steel, string who, JointResult r)
            {
                List<double[]> need = new List<double[]>(); FastenerKind kind = KindOf(F); double e = 0, l = 0, h = 0, a1 = 0, a2 = 0; double g0 = At.Min(p => p[up ? 1 : 0]), c0 = At.Min(p => p[up ? 0 : 1]), c1 = At.Max(p => p[up ? 0 : 1]);
                for (int i = 0; i < At.Count; i++)
                {
                    double x = sign * (up ? Z[i] : X[i]), z = sign * (up ? X[i] : Z[i]), f = Math.Sqrt(x * x + z * z); if (f < 1e-6) { x = -1; f = 1; } double angle = Math.Acos(Math.Max(-1, Math.Min(1, -x / f))) * 180 / Math.PI; JointSpacing s = r.New ? Gaps(r, F, m.RhoK, angle, Predrilled, m.Lvl, steel) : Spacing(kind, F.D, m.RhoK, angle, Predrilled, Effective(F)); double k = steel && !r.New ? 0.7 : 1, end0 = r.New ? 89.9 : 90, tilt = r.New ? 0.002 : 1e-6;   // 8.3.1.4
                    bool nail = kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && !(kind == FastenerKind.Screw && !r.New && Effective(F) > 6); if (!nail) k = 1; a1 = Math.Max(a1, s.Along * k); a2 = Math.Max(a2, s.Across * k);
                    if (At[i][up ? 1 : 0] < g0 + 1e-6) e = Math.Max(e, angle < end0 ? s.EndLoaded : s.EndFree); if (At[i][up ? 0 : 1] < c0 + 1e-6) l = Math.Max(l, z < -tilt * f ? s.EdgeLoaded : s.EdgeFree); if (At[i][up ? 0 : 1] > c1 - 1e-6) h = Math.Max(h, z > tilt * f ? s.EdgeLoaded : s.EdgeFree);
                }
                if (Pulled && F.Screw) { double[] p = Pull(r, F, Predrilled); a1 = Math.Max(a1, p[0]); a2 = Math.Max(a2, p[1]); if (r.New) { l = Math.Max(l, p[2]); h = Math.Max(h, p[2]); } }   // Table 8.6 as well
                string table = r.New ? (m.Lvl ? "Tables 11.17, 11.18" : "Table 11.16") + (F.Nail || F.Screw ? Predrilled ? ", pre-drilled" : ", not pre-drilled" : "") : kind == FastenerKind.Dowel ? "Table 8.5" : kind == FastenerKind.Bolt || kind == FastenerKind.Screw && Effective(F) > 6 ? "Table 8.4" : Predrilled ? "Table 8.2, pre-drilled" : "Table 8.2, not pre-drilled"; bool sm = At.Select(p => Math.Round(p[up ? 1 : 0], 3)).Distinct().Count() > 1, am = At.Select(p => Math.Round(p[up ? 0 : 1], 3)).Distinct().Count() > 1;
                if (sm) Add(r, who + ": along the grain, a1", table, "mm", a1, along, "", true); if (am) Add(r, who + ": across the grain, a2", table, "mm", a2, across, "", true); if (!double.IsNaN(end)) Add(r, who + ": to the end, a3", table, "mm", e, end, "", true);
                if (!up) { Add(r, who + ": to the lower edge, a4", table, "mm", l, low, "", true); Add(r, who + ": to the upper edge, a4", table, "mm", h, high, "", true); } else Add(r, who + ": to the edge, a4", table, "mm", Math.Max(l, h), Math.Min(low, high), "", true);
                if (kind != FastenerKind.Bolt && kind != FastenerKind.Dowel && !Predrilled && (r.New ? m.RhoK > (m.Lvl ? 600 : 500) || F.Nail && F.D >= 6 || F.Screw && F.Inner >= 6 : m.RhoK > 500 || F.Nail && F.D > 6)) Add(r, who + ": pre-drilling", JointDesign.C(r, "8.3.1.1(2)", "11.3.11(1)"), "", 1, 0, "Has to be pre-drilled: " + (m.RhoK > 500 ? "ρ_k is above 500 kg/m³." : F.Screw ? "a screw with a core of 6 mm or more." : r.New ? "nails of 6 mm or more." : "nails above 6 mm."), true);
            }
        }

        public static string Word(Fastener f) { return f.Type.ToLowerInvariant(); }
        private static void Add(JointResult r, string name, string clause, string unit, double ed, double rd, string note, bool distance, Action<WorkStep> work = null)
        {
            CheckRow c = new CheckRow { Name = name, Clause = clause, Unit = unit, Ed = Math.Abs(ed), Rd = rd, Note = note }; if (!double.IsNaN(rd)) { c.Eta = rd > 1e-9 ? c.Ed / rd : c.Ed < 1e-9 ? 0 : 9.99; if (!distance) c.Work = work; } r.Rows.Add(new JointRow { Row = c, Distance = distance });
        }

        // ------------------------------------------------------------------ the joints

        public static JointResult Check(JointInput q, JointForce f)
        {
            if (q.Kind == JointKind.Bolts) { double all = Kmod(q, f.Duration); JointResult many = new JointResult { Kmod = all, GammaM = q.GammaM, New = q.New, Duration = f.Duration }; if (q.Rows < 1 || q.Columns < 1) throw new ArgumentException("There has to be at least one bolt."); Bolts(q, f, all, all / q.GammaM, many); return many; }
            if (q.Kind == JointKind.Plates) { double all = Kmod(q, f.Duration); JointResult many = new JointResult { Kmod = all, GammaM = q.GammaM, New = q.New, Duration = f.Duration }; Plates(q, f, all, all / q.GammaM, many); return many; }
            if (q.Kind == JointKind.Butt) { double all = Kmod(q, f.Duration); JointResult two2 = new JointResult { Kmod = all, GammaM = q.GammaM, New = q.New, Duration = f.Duration }; Butt(q, f, all, all / q.GammaM, two2); return two2; }
            if (q.A == null) throw new ArgumentException("There is no member that brings the load."); if (double.IsNaN(q.A.RhoK)) throw new ArgumentException("The material of the first member has no density ρ_k."); bool two = q.Kind != JointKind.HoldDown && q.Kind != JointKind.Base && q.Kind != JointKind.Splice && q.Kind != JointKind.SplicePlates; if (two && (q.B == null || double.IsNaN(q.B.RhoK))) throw new ArgumentException("Choose the member that receives the load, with its density ρ_k.");
            if (q.Rows < 1 || q.Columns < 1 || q.Rows2 < 1 || q.Columns2 < 1) throw new ArgumentException("There has to be at least one fastener."); double k = Kmod(q, f.Duration), kc = k / q.GammaM; JointResult r = new JointResult { Kmod = k, GammaM = q.GammaM, New = q.New, Duration = f.Duration, EndB = q.B != null && q.B.Upright ? double.NaN : q.EndB, NextAt = q.B != null && q.B.Upright ? double.NaN : q.NextAt, Alike = q.Alike };
            if (q.Kind == JointKind.InclinedScrews) Inclined(q, f, kc, r); else if (q.Kind == JointKind.OnTop) OnTop(q, f, k, kc, r); else if (q.Kind == JointKind.SideBySide) Beside(q, f, kc, r); else if (q.Kind == JointKind.Tenon) Tenon(q, f, kc, r); else if (q.Kind == JointKind.Step) Step(q, f, k, r); else if (q.Kind == JointKind.EndGrain) EndGrain(q, f, kc, r); else if (q.Kind == JointKind.Along) Along(q, f, kc, r); else if (q.Kind == JointKind.SpliceBoards) Boards(q, f, k, kc, r); else Steel(q, f, k, kc, r);
            Assumed(q, r); return r;
        }

        /// <summary>What the model has at the joint but the checks do not count, the largest of all combinations.</summary>
        private static void Rest(IList<JointForce> all, List<string> notes)
        {
            if (all.Count == 0) return; Func<Func<JointForce, double>, double> top = v => all.Max(x => Math.Abs(v(x))); JointForce f = new JointForce { N = top(x => x.N), V = top(x => x.V), Side = all[0].Layers != null ? top(x => x.Side) : 0, Twist = top(x => x.Twist), Moment = top(x => x.Moment) };
            foreach (KeyValuePair<string, double> rest in new[] { new KeyValuePair<string, double>("a force out of the plane of the joint of " + Math.Abs(f.Side).ToString("0.0") + " kN", Math.Abs(f.Side)), new KeyValuePair<string, double>("a twist of " + Math.Abs(f.Twist).ToString("0.0") + " kNm", Math.Abs(f.Twist) * 10), new KeyValuePair<string, double>("an end moment of " + Math.Abs(f.Moment).ToString("0.0") + " kNm", Math.Abs(f.Moment) * 5) })
                if (rest.Value > Math.Max(0.5, 0.05 * (Math.Abs(f.N) + Math.Abs(f.V)))) notes.Add("The model has " + rest.Key + " here, which is not in these checks.");
        }

        private static IEnumerable<double> Line(int n, double pitch) { return Enumerable.Range(0, n).Select(i => (i - (n - 1) / 2.0) * pitch); }

        /// <summary>Splitting by a force across the grain, (8.4). he: from the loaded edge to the furthest fastener. The whole force is taken for the larger shear force beside it.</summary>
        private static void Split(JointResult r, string who, double force, double b, double h, double he, double k, JointMember m = null, double end = double.NaN) { if (Math.Abs(force) < 1 || he >= h * 0.999 || he <= 0) return; if (r.New) { Split25(r, who, force, b, h, he, k, m, end); return; } Add(r, who + ": splitting", "(8.4), h_e " + he.ToString("0") + " mm", "kN", force / 1e3, 14 * b * Math.Sqrt(he / (1 - he / h)) * k / 1e3, "", false, SplitWork(r, b, h, he, 14 * b * Math.Sqrt(he / (1 - he / h)) * k / 1e3)); }

        /// <summary>Steel plate in a slot, angles on both sides, splice and hold-down: a group in the first member, and one in the receiving member.</summary>
        private static void Steel(JointInput q, JointForce f, double k, double kc, JointResult r)
        {
            JointMember a = q.A; Fastener p = q.First; bool through = p.Type == "Bolt" || p.Type == "Dowel", foot = q.Kind == JointKind.Base, inside = q.Kind == JointKind.PlateInside || q.Kind == JointKind.Splice || foot && !q.Outside, strap = q.Kind == JointKind.HoldDown, hang = q.Kind == JointKind.Hanger, splice = q.Kind == JointKind.Splice || q.Kind == JointKind.SplicePlates; if ((q.Kind == JointKind.SplicePlates || foot && q.Outside) && p.Type != "Bolt") throw new ArgumentException("Steel plates on both sides need bolts through the member."); if (hang && through) throw new ArgumentException("A joist hanger takes nails or screws."); double V = strap ? 0 : f.V * 1e3, N = (strap || foot && q.Stands ? Math.Max(0, f.N) : f.N) * 1e3, pen = p.L - q.Steel; if (inside && !through) throw new ArgumentException("A plate in a slot needs bolts or dowels."); if (q.Kind == JointKind.Angles && p.Type == "Dowel") throw new ArgumentException("Steel on the outside needs bolts, screws or nails: a dowel would fall out.");
            Group g = new Group { F = p, Predrilled = q.Predrilled1, M1 = a, Up1 = false, Steel = q.Steel, Pitch1 = q.A1, Fx = -N, Fz = V }; double x0 = (splice ? q.Gap / 2 : foot && q.Stands ? 0 : q.Gap) + q.A3;   // a splice: from its middle
            foreach (double z in Line(q.Rows, q.A2)) for (int i = 0; i < q.Columns; i++) g.At.Add(new[] { x0 + i * q.A1, z });
            double middle = x0 + (q.Columns - 1) * q.A1 / 2, thick = a.B; g.M = -middle * V;   // the hinge is at the face of the receiving member
            if (hang) { g.M = 0; if (V > 0) { double nails = 2 * g.At.Count; g.Fz = V * nails / (nails + 2); g.Hung = V; } }   // EN 1995-1-1:2025, G.3.5(3), (4): equal shares, the seat counts as two more, and the header takes the moment
            if (inside) { g.Joint = ShearJoint.SteelInside; g.Planes = 2; g.T1 = (a.B - q.Steel) / 2; g.Fax = Rope(r, p, g.T1, g.T1, a, a, q.Steel); g.FaxWork = RopeWork(r, p, g.T1, g.T1, a, a, q.Steel); thick = a.B - q.Steel; }
            else if (through) { g.Joint = strap ? ShearJoint.SteelTimber : ShearJoint.SteelOutside; g.Planes = strap ? 1 : 2; g.T1 = g.T2 = a.B; g.Fax = Rope(r, p, a.B, a.B, a, null, q.Steel); g.FaxWork = RopeWork(r, p, a.B, a.B, a, null, q.Steel); }
            else
            {
                g.Joint = ShearJoint.SteelTimber; g.Planes = strap ? 1 : 2; g.T1 = pen; g.Fax = Rope(r, p, pen, Thread(p, pen), a, null, q.Steel, q.Predrilled1); g.FaxWork = RopeWork(r, p, pen, Thread(p, pen), a, null, q.Steel, q.Predrilled1); Penetration(r, strap ? "Stud" : "First member", p, pen); double room = a.B - pen; if (!strap) Add(r, "First member: thickness behind the point", JointDesign.C(r, "8.3.1.1(7)", "11.3.9.2"), "mm", pen + 4 * p.D, a.B, "Fasteners from both sides overlap in the middle: less than 4 d is left.", true); if (room < 0) throw new ArgumentException(p.Id + " is longer than the first member is thick."); thick = Math.Min(a.B, strap ? pen : 2 * pen);
            }
            if (g.T1 <= 0) throw new ArgumentException("The steel is thicker than the member, or the fastener is too short."); string who = strap ? "Stud" : "First member"; g.Solve(kc, who, r); if (g.Use == null) return; double free = (a.H - (q.Rows - 1) * q.A2) / 2; g.Distances(a, false, 1, q.A3, free, free, q.A1, q.A2, !inside, who, r); if (!hang || V < 0) Split(r, who, V, thick, a.H, free + (q.Rows - 1) * q.A2, kc, a, q.A3);
            if (r.New && N > 0) Pulled25(q, a, N, k, inside, through, strap, g.T1, who, r); else if (through && N > 0) { Net(q, a, g, N, k, inside, strap, r); }
            r.Kser = Stiffness(r, p, a.RhoMean, a.RhoMean, q.Predrilled1, true, g.Planes, q.Columns, q.Rows, Math.Atan2(Math.Abs(V), Math.Abs(N)) * 180 / Math.PI);   // steel to timber doubles K_ser
            for (int i = 0; i < g.At.Count; i++) { double[] t = g.At[i]; double z = t[1] - a.H / 2; foreach (int s in through || strap ? new[] { 1 } : new[] { 1, -1 }) { double y0 = s * (a.B / 2 + (inside ? 0 : q.Steel)), y1 = through ? -y0 : s * (a.B / 2 - pen); r.Pins.Add(new JointPin { P = new[] { t[0], y0, z }, Q = new[] { t[0], y1, z }, D = p.D, Head = Head(p), HeadBoth = p.Type == "Bolt", Use = g.Use[i] }); } }
            if (strap) { if (f.N > 0) Add(r, "Bracket and anchor", "declared", "kN", f.N, q.Declared, double.IsNaN(q.Declared) ? "Enter the design tension its approval and the anchor allow." : "", false); else r.Notes.Add("There is no tension here in this combination."); }
            if (foot) { Foot(q, f, k, thick, r); return; }
            if (splice) { if (Math.Abs(V) > 0) r.Notes.Add("Splice: the shear force acts in the middle of the joint."); }
            if (q.Kind == JointKind.PlateInside || q.Kind == JointKind.Angles || hang) SecondGroup(q, Turned(q, f), kc, r, hang ? Math.Abs(f.V) * middle : 0); Sideways(q, f, r, strap);   // the moment stays what it is before turning
            if (hang) { Add(r, "Hanger itself", "declared", "kN", Math.Sqrt(V * V + N * N) / 1e3, q.Declared, double.IsNaN(q.Declared) ? "Enter the design load its approval gives." : "", false); r.Notes.Add("Joist hanger by EN 1995-1-1:2025, Annex G.3.5" + JointDesign.C(r, ", fasteners by EN 1995-1-1:2004", "") + ". The main beam has to be held against turning."); return; }
            r.Notes.Add(strap ? "Not checked: the steel of the bracket beyond its declared value, and the foundation." : "Not checked: the steel parts and their welds (EN 1993-1-8).");
        }

        /// <summary>Post base: pressure of the end grain on the base plate, and what the steel foot and its anchors take by their own design.</summary>
        private static void Foot(JointInput q, JointForce f, double k, double wood, JointResult r)
        {
            JointMember a = q.A; double down = -f.N * 1e3, slot = q.Outside ? 0 : q.Steel, wide = Math.Min(a.B, q.FootB > 0 ? q.FootB : a.B) - slot, deep = Math.Min(a.H, q.FootH > 0 ? q.FootH : a.H); if (q.Stands && wide <= 0) throw new ArgumentException("The base plate is narrower than the slot.");
            if (q.Stands && down > 0) { double rd = a.Fc * wide * deep * k / a.GammaM / 1e3; Add(r, "Post: end grain on the base plate", C(r, "(6.2)", "(8.4)"), "kN", down / 1e3, rd, double.IsNaN(a.Fc) ? "The material has no f_c,0,k." : "", false, PressWork(r, "f_c.0.k", a.Fc, 1, wide, deep, a.GammaM, C(r, "(6.2)", "(8.4)"), rd)); }
            else if (down > 0) Add(r, "Foot: pressure", "declared", "kN", down / 1e3, q.DeclaredPress, double.IsNaN(q.DeclaredPress) ? "The post does not stand on the plate, so the plates carry the pressure and can buckle. Enter what the foot takes." : "", false);
            double level = Math.Sqrt(f.V * f.V + f.Side * f.Side); if (f.N > 0.001) Add(r, "Foot and anchors: pull", "declared", "kN", f.N, q.Declared, double.IsNaN(q.Declared) ? "Enter the design pull of the foot with its anchors, plate, welds and foundation." : "", false); if (level > 0.001) Add(r, "Foot and anchors: level force", "declared", "kN", level, q.DeclaredSide, double.IsNaN(q.DeclaredSide) ? "Enter the design level force of the foot with its anchors, at the underside of the post." : "", false);
            if (f.N > 0.001 && level > 0.001 && !double.IsNaN(q.Declared) && !double.IsNaN(q.DeclaredSide)) { double x = f.N / q.Declared, y = level / q.DeclaredSide; Add(r, "Foot and anchors: pull and level force", "sum", "", x + y, 1, "", false, SumWork(x, y, 1, x + y, "linear, on the safe side")); }
            if (Math.Abs(f.Moment) > 0.02 * a.H / 1e3 * (Math.Abs(f.N) + Math.Abs(f.V)) + 0.02) Add(r, "Post: moment at the foot", "", "kNm", Math.Abs(f.Moment), double.NaN, "The post is held against turning in the model, but this foot counts as a hinge. Release it there, or design a foot that takes the moment.", false);
            if (Math.Abs(f.Side) > Little(new JointForce { N = Math.Max(0, f.N), V = f.V })) Add(r, "Post: force square to the plates", "", "kN", Math.Abs(f.Side), double.NaN, "It bends the plates and pushes the post along the bolts. Turn the foot, or hold the post there in another way.", false);
            r.Notes.Add("Post base: the level force acts at the underside of the post, so the fasteners take it with its lever. The foot counts as a hinge. The steel, its welds, the anchors and the foundation are not checked here." + (q.Stands ? " Pressure goes from end grain to steel: the cut has to be flat and tight, and dry." : ""));
        }

        private static double Head(Fastener f) { return !double.IsNaN(f.DHead) ? f.DHead : f.Type == "Dowel" ? 0 : 2 * f.D; }
        private static double Thread(Fastener f, double inWood) { return double.IsNaN(f.LThread) ? 0.6 * inWood : Math.Min(f.LThread, inWood); }
        private static double Rope(JointResult r, Fastener f, double pen, double thread, JointMember point, JointMember head, double steel, bool drilled = false) { double v = Axial(r, f, pen, thread, point.RhoK, 90, head == null ? double.NaN : head.RhoK, Under(r, head, pen), point.Fc90, steel, drilled, head != null && head.Lvl); return double.IsNaN(v) ? 0 : v; }
        private static void Penetration(JointResult r, string who, Fastener f, double pen) { Add(r, who + ": point side", JointDesign.C(r, f.Nail ? "8.3.1.2" : "8.7.2(3)", "Table 11.15"), "mm", (f.Nail && f.Shank == "smooth" ? 8 : 6) * f.D, Math.Max(0, pen), "", true); }

        /// <summary>Tension in the net section, (6.1), and block or plug shear, Annex A.</summary>
        private static void Net(JointInput q, JointMember a, Group g, double N, double k, bool inside, bool strap, JointResult r)
        {
            double hole = q.First.Type == "Bolt" ? q.First.D + 1 : q.First.D, wide = a.B - (inside ? q.Steel : 0); if (double.IsNaN(a.Ft) || double.IsNaN(a.Fv)) { Add(r, "First member: net section, block shear", "", "kN", N / 1e3, double.NaN, "The material has no f_t,0,k or f_v,k.", false); return; }
            Add(r, "First member: net section", "(6.1)", "kN", N / 1e3, wide * (a.H - q.Rows * hole) * a.Ft * k / a.GammaM / 1e3, "", false, NetWork(r, wide, a.H, q.Rows, hole, a, wide * (a.H - q.Rows * hole) * a.Ft * k / a.GammaM / 1e3)); double t = inside ? g.T1 : a.B, lv = 2 * ((q.Columns - 1) * (q.A1 - hole) + q.A3 - hole / 2), lt = (q.Rows - 1) * (q.A2 - hole); if (lv <= 0) return;
            ShearResult s = ConnectionMath.Shear(new ShearInput { Joint = g.Joint, Kind = KindOf(q.First), D = q.First.D, T1 = t, T2 = t, Rho1 = a.RhoK, Rho2 = a.RhoK, Steel = q.Steel, Fu = q.First.Fu, FaxRk = g.Fax, My = Bending(q.First) }); double fh = s.Fh1, d = q.First.D, one = Math.Sqrt(s.My / (fh * d)); string plug = "";
            Func<string, double> block = mode =>
            {
                bool full = g.Joint == ShearJoint.SteelOutside || (inside ? mode == "f" : mode == "e"); if (full) return Math.Max(1.5 * lt * t * a.Ft, 0.7 * lv * t * a.Fv); plug = "plug";   // letters of Shear: a, b thin; c one hinge, d two hinges, e embedment
                double ef = inside ? mode == "g" ? t * (Math.Sqrt(2 + 4 * one * one / (t * t)) - 1) : 2 * one : mode == "a" ? 0.4 * t : mode == "b" ? 1.4 * one : mode == "c" ? t * (Math.Sqrt(2 + 4 * one * one / (t * t)) - 1) : 2 * one; return Math.Max(1.5 * lt * t * a.Ft, 0.7 * lv / 2 * (lt + 2 * ef) * a.Fv);
            };
            string[] m = s.Mode.Split('/'); double w = Math.Max(0, Math.Min(1, (q.Steel - 0.5 * d) / (0.5 * d))), rk = m.Length == 1 ? block(m[0]) : block(m[0]) + w * (block(m[1]) - block(m[0])); if (inside) rk *= 2; Add(r, "First member: block shear", "Annex A" + (plug.Length > 0 ? ", plug" : ""), "kN", N / 1e3, rk * k / q.GammaM / 1e3, "", false, BlockWork(q, a, g, t, hole, m, inside, w, rk * k / q.GammaM / 1e3, r));
        }

        /// <summary>The fasteners of a steel part in the face of the receiving member: shear, and withdrawal when the first member pulls.</summary>
        private static void SecondGroup(JointInput q, JointForce f, double kc, JointResult r, double moment)
        {
            JointMember b = q.B; Fastener p = q.Second; if (p == null) throw new ArgumentException("Choose the fasteners in the receiving member."); if (q.Kind != JointKind.PlateInside) { if (q.Columns2 != 2) throw new ArgumentException("There is one column of fasteners on each side: enter 2 columns."); Add(r, "Steel: fasteners clear of the first member", "", "mm", q.A.B + 2 * q.Steel + 4 * p.D, q.Side2, "", true); }
            if (p.Type == "Dowel") throw new ArgumentException("Dowels cannot hold steel to the face of the receiving member."); bool bolt = p.Type == "Bolt"; double pen = bolt ? b.Into : p.L - q.Steel; if (pen <= 0 || pen > b.Into + 1e-6) throw new ArgumentException(p.Id + (pen <= 0 ? " is too short." : " is longer than the receiving member is thick.")); int n = q.Rows2 * q.Columns2; double N = Math.Max(0, f.N) * 1e3, V = f.V * 1e3; if (!bolt) Penetration(r, "Receiving member", p, pen); bool hanger = q.Kind == JointKind.Hanger;
            Group g = new Group { F = p, Predrilled = q.Predrilled2, Pulled = N > 1 || moment > 0.001, Joint = ShearJoint.SteelTimber, M1 = b, Up1 = b.Upright, T1 = pen, T2 = pen, Steel = q.Steel, Pitch1 = b.Upright ? q.Up2 : q.Side2, Fx = f.Side * 1e3, Fz = -V }; foreach (double z in Line(q.Rows2, q.Up2)) foreach (double y in Line(q.Columns2, q.Side2)) g.At.Add(new[] { y, z });
            double thread = Thread(p, pen), axial = Axial(r, p, pen, thread, b.RhoK, 90, double.NaN, 0, b.Fc90, q.Steel, q.Predrilled2); Action<WorkStep> pulls = AxialWork(r, p, pen, thread, b.RhoK, 90, double.NaN, 0, b.Fc90, q.Steel, q.Predrilled2); if (!r.New || !g.Pulled) { g.FaxWork = pulls; g.Fax = double.IsNaN(axial) ? 0 : axial; }   // 11.3.7(3): no rope effect in a fastener that is pulled
            g.Solve(kc, "Receiving member", r); if (g.Use == null) return;
            double shear = r.Rows.Where(x => !x.Distance && x.Row.Name.StartsWith("Receiving member") && x.Row.Done).Select(x => x.Row.Eta).DefaultIfEmpty(0).Max();
            double worst = 0; if (hanger)
            {
                // G.3.5: the hanger turns about a point 10 mm above its seat (uplift: at its upper end), the pull grows from there
                double foot = q.A.H / 2 - 10, half2 = (q.Rows2 - 1) * q.Up2 / 2; Add(r, "Steel: lowest fastener above the seat", "G.3.5(2)", "mm", 10, q.A.H / 2 - half2, "", true); double high = half2 + 10; double[] z = g.At.Select(t => Math.Max(0, V >= 0 ? t[1] + foot : high - t[1])).ToArray(); double zmax = z.Max(), sum = z.Sum(t => t * t), pull = moment * 1e3 * zmax / sum + N / n, one = axial * Many(r, p, n, false) / n * kc; bool smooth = p.Nail && p.Shank == "smooth"; double t1 = pull / one;
                if (pull > 1 && b.Upright) Rolling(r, "Receiving member", q.Rows2, q.Up2, 1, 0, Used(r, p, thread, true), p.D);
                if (pull > 1) { Add(r, "Receiving member: pulled out, top fastener", "G.3.5(4), moment " + (moment / 1e3).ToString("0.00") + " kNm", "kN", pull / 1e3, one / 1e3, double.IsNaN(axial) ? "No withdrawal value for " + p.Id + " (f_ax,k, f_tens,k in the list), or too little of it in the wood." : "", false, PullWork(r, p, n, true, pulls, axial, one / 1e3, moment, zmax, sum, N, pull)); if (!double.IsNaN(t1)) { worst = smooth ? t1 + shear : Math.Sqrt(t1 * t1 + shear * shear); string rule = smooth ? JointDesign.C(r, "(8.27)", "(11.22), p 1") : "(G.3)"; Add(r, "Receiving member: shear and pull", rule, "", worst, 1, "", false, Both(t1, shear, worst, rule, smooth)); } if (smooth) Add(r, "Receiving member: smooth nails, pull", JointDesign.C(r, "8.3.2(1)", "11.2.2.3(2)"), "", 1, f.Duration <= LoadDuration.LongTerm ? 0 : 1, f.Duration <= LoadDuration.LongTerm ? "Smooth nails must not carry permanent or long-term load along their axis." : "", false); }
                if (zmax > 300 || q.A.B > 250) Add(r, "Limits of the hanger rule", "G.3.5(2)", "", 1, double.NaN, "It covers fasteners up to 300 mm above the seat and joists up to 250 mm wide.", false);
            }
            else if (N > 1)
            {
                double rd = axial * Many(r, p, n, false) * kc; Add(r, "Receiving member: pulled out", JointDesign.C(r, p.Nail ? "(8.23), (8.24)" : bolt ? "8.5.2" : "(8.38), (8.40)", "(11.1)"), "kN", N / 1e3, rd / 1e3, double.IsNaN(axial) ? "No withdrawal value for " + p.Id + " (f_ax,k, f_tens,k in the list), or too little thread in the wood." : "", false, PullWork(r, p, n, false, pulls, axial, rd / 1e3, 0, 0, 1, N, 0)); double t = N / rd;
                if (p.Nail && p.Shank == "smooth" && f.Duration <= LoadDuration.LongTerm) Add(r, "Receiving member: smooth nails, lasting pull", JointDesign.C(r, "8.3.2(1)", "11.2.2.3(2)"), "", 1, 0, "Smooth nails must not carry permanent or long-term load along their axis.", false);
                if (r.New && !double.IsNaN(t)) { double pw = Power(r, p, g.Mode), sum = Sum(t, shear, pw); Add(r, "Receiving member: shear and pull", Rule(r, pw), "", sum, 1, "", false, SumWork(t, shear, pw, sum, Rule(r, pw))); worst = sum; }
                if (r.New && !bolt) { PullSplit(r, "Receiving member, pulled", N, b.Face, b.Into, pen, thread, p, kc, b); Rolling(r, "Receiving member", b.Upright ? q.Rows2 : q.Columns2, b.Upright ? q.Up2 : q.Side2, b.Upright ? q.Columns2 : q.Rows2, b.Upright ? q.Side2 : q.Up2, Used(r, p, thread, true), p.D); }
                if (!r.New && !double.IsNaN(t) && !bolt) { bool line = p.Nail && p.Shank == "smooth"; Add(r, "Receiving member: shear and pull", line ? "(8.27)" : "(8.28)", "", line ? t + shear : t * t + shear * shear, 1, "", false, Both(t, shear, line ? t + shear : t * t + shear * shear, line ? "(8.27)" : "(8.28)", line)); }
            }
            double off = b.Upright ? 0 : Math.Max(0, (q.A.H - b.Face) / 2), centre = b.Upright ? 0 : q.A.H / 2, side = (b.Upright ? b.Face : q.Side2 * q.Columns2) / 2 - (q.Columns2 - 1) * q.Side2 / 2, half = (q.Rows2 - 1) * q.Up2 / 2, top = centre - half, low = b.Face - centre - half;   // tops level
            g.Distances(b, b.Upright, 1, double.NaN, b.Upright ? side : low, b.Upright ? side : top, b.Upright ? q.Up2 : q.Side2, b.Upright ? q.Side2 : q.Up2, true, "Receiving member", r); if (!b.Upright) Split(r, "Receiving member", V, pen, b.Face, V > 0 ? low + 2 * half : top + 2 * half, kc, b);
            for (int i = 0; i < n; i++) r.Pins.Add(new JointPin { Second = true, P = new[] { q.Steel, g.At[i][0], g.At[i][1] - q.A.H / 2 }, Q = new[] { -pen, g.At[i][0], g.At[i][1] - q.A.H / 2 }, D = p.D, Head = Head(p), HeadBoth = bolt, Use = Math.Max(Math.Max(g.Use[i], shear), worst) }); if (off > 0) r.Notes.Add("The first member is deeper than the receiving one.");
        }

        /// <summary>
        /// A tenon in a mortise, EN 1995-1-1:2025, 11.11.2, and the splitting of the receiving beam, 11.6. Formula (11.109) of the edition at hand has lost its brackets; here it is
        /// k_z = b (1 + 2 (1 - b)²) (2 - a) as in DIN EN 1995-1-1/NA:2013 (NA.164), which gives 1 for a tenon as high as the beam; (11.109) is printed with 2 b²: the lower one counts there.
        /// </summary>
        private static void Tenon(JointInput q, JointForce f, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; double V = f.V * 1e3, he = a.H - q.Below, above = he - q.TenonH; if (above < -1e-6 || q.TenonB > a.B + 1e-6) throw new ArgumentException("The tenon is larger than the first member."); if (b.Upright ? q.TenonB > b.Face : he > b.Face) throw new ArgumentException("The tenon does not fit into the receiving member."); if (q.TenonL > b.Into) throw new ArgumentException("The tenon is longer than the receiving member is thick.");
            List<string> no = new List<string>(); if (q.TenonL < 15 || q.TenonL > 60) no.Add("length 15 to 60 mm"); if (a.H > 300) no.Add("beams up to 300 mm deep"); if (a.H < 1.5 * a.B - 1e-6 || a.H > 2.5 * a.B + 1e-6) no.Add("depth 1.5 to 2.5 times the width"); if (q.Below > above + 1e-6) no.Add("not more cut away below than above"); if (q.Below > a.H / 3 + 1e-6) no.Add("cut away below at most a third of the depth"); if (q.TenonH < a.H / 6 - 1e-6) no.Add("height at least a sixth of the depth"); if (a.Upright) no.Add("a beam, not a post"); if (!Square(q)) no.Add("a level member, square to the other");
            if (V < -1) Add(r, "Uplift", "", "kN", V / 1e3, double.NaN, "The rule is for load downwards only. Use screws or a peg.", false); if (Math.Abs(f.N) > 0.001) Add(r, f.N > 0 ? "Tension" : "Compression", "", "kN", f.N, double.NaN, f.N > 0 ? "A tenon does not hold tension. Use a peg or screws." : "Pressure of the shoulder is not checked here.", false);
            if (no.Count > 0) Add(r, "Limits of the tenon rule", "11.11.2", "", 1, double.NaN, "It needs: " + string.Join(", ", no) + ".", false);
            else
            {
                double part = q.TenonH / he, x = q.TenonL / 2, kz = part * (1 + 2 * (r.New ? Math.Min(part * part, (1 - part) * (1 - part)) : (1 - part) * (1 - part))) * (2 - he / a.H), kvn = ConnectionMath.NotchFactor(a.Glulam ? 6.5 : 5, a.H, he, x, 0), kh = a.Lvl ? 1 : a.Glulam ? Math.Max(0.9, Math.Min(1.1, Math.Pow(600 / a.H, 0.1))) : Math.Max(1, Math.Min(1.3, Math.Pow(150 / a.H, 0.2))), kv = a.Lvl ? 1 : r.New ? Math.Min(1, kh * (a.Glulam ? 2.75 : 2.3) / a.Fv) : 0.67;
                Add(r, "Tenon: shear", (r.New ? "(11.108)" : "DIN NA (NA.163)") + ", k_z " + kz.ToString("0.00") + ", k_v,n " + kvn.ToString("0.00"), "kN", Math.Max(0, V) / 1e3, 2.0 / 3 * q.TenonB * he * kvn * kz * kv * a.Fv * kc / 1e3, double.IsNaN(a.Fv) ? "The material has no f_v,k." : "", false, TenonWork(q, r, he, a.Glulam ? 6.5 : 5, x, kh, kv, 2.0 / 3 * q.TenonB * he * kvn * kz * kv * a.Fv * kc / 1e3));
                double fc = b.Upright || double.IsNaN(b.Fc90) ? a.Fc90 : Math.Min(a.Fc90, b.Fc90); Add(r, "Tenon: bearing", "(11.108), l_ef " + Math.Min(q.TenonL + 30, 2 * q.TenonL).ToString("0") + " mm", "kN", Math.Max(0, V) / 1e3, 1.7 * q.TenonB * Math.Min(q.TenonL + 30, 2 * q.TenonL) * fc * kc / 1e3, double.IsNaN(fc) ? "The material has no f_c,90,k." : "", false, TenonBearingWork(q, r, fc, 1.7 * q.TenonB * Math.Min(q.TenonL + 30, 2 * q.TenonL) * fc * kc / 1e3));
                double low = b.Face - he; if (!b.Upright && V > 1 && low < 0.7 * b.Face) Add(r, "Receiving member: splitting", "(11.54), h_e " + low.ToString("0") + " mm", "kN", V / 1e3, (b.Lvl ? 1 : b.Glulam ? 0.8 : 0.6) * (0.05 * b.RhoK + 2) * q.TenonL * Math.Sqrt(low / (1 - low / b.Face)) * Near(r, b.Glulam || b.Lvl ? low : b.Face) * kc / 1e3, "", false, TenonSplitWork(q, r, low, (b.Lvl ? 1 : b.Glulam ? 0.8 : 0.6) * (0.05 * b.RhoK + 2) * q.TenonL * Math.Sqrt(low / (1 - low / b.Face)) * Near(r, b.Glulam || b.Lvl ? low : b.Face) * kc / 1e3));
            }
            if (Math.Abs(f.Side) > Little(f)) Add(r, "Force sideways", "", "kN", Math.Abs(f.Side), double.NaN, "The rule for the tenon is for load downwards only. Hold it sideways with screws or a peg.", false);
            r.Notes.Add("Tenon by EN 1995-1-1:2025, 11.11.2 (second generation). k_z (11.109) is taken in the form of the German annex, NA.164. Tops are level. What the mortise takes away from the receiving member is not checked: do that with its bending moment.");
        }

        /// <summary>Two members side by side with fasteners through both; or the first one between two halves.</summary>
        private static void Beside(JointInput q, JointForce f, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; Fastener p = q.First; bool through = p.Type == "Bolt" || p.Type == "Dowel"; if (!Square(q)) throw new ArgumentException("For members at an angle side by side use the kind for several members on through bolts."); if (q.Both && !through) throw new ArgumentException("With the receiving member on both sides use bolts or dowels."); double tb = b.Upright ? b.Face : b.Into, wide = b.Upright ? b.Into : b.Face, pen = through ? tb : p.L - a.B, V = f.V * 1e3, N = f.N * 1e3;
            if (!through) { if (pen > tb) throw new ArgumentException(p.Id + " is longer than both members are thick."); Penetration(r, "Receiving member", p, pen); if (pen <= 0) throw new ArgumentException(p.Id + " does not reach the receiving member."); }
            Group g = new Group { F = p, Predrilled = q.Predrilled1, Joint = q.Both ? ShearJoint.TimberTimberTimber : ShearJoint.TimberTimber, Planes = q.Both ? 2 : 1, M1 = q.Both ? b : a, M2 = q.Both ? a : b, T1 = q.Both ? tb : a.B, T2 = q.Both ? a.B : pen, Up1 = q.Both && b.Upright, Up2 = !q.Both && b.Upright, Fx = -N, Fz = V };
            double pb = b.Upright ? q.A2 : q.A1; g.Pitch1 = q.Both ? pb : q.A1; g.Pitch2 = q.Both ? q.A1 : pb; double apart = Math.Abs(f.Side) * 1e3; bool pulls = apart > 1; if (!pulls || !r.New) { g.Fax = Rope(r, p, pen, Thread(p, pen), b, a, 0, q.Predrilled1); g.FaxWork = RopeWork(r, p, pen, Thread(p, pen), b, a, 0, q.Predrilled1); } g.Pulled = pulls; foreach (double z in Line(q.Rows, q.A2)) foreach (double x in Line(q.Columns, q.A1)) g.At.Add(new[] { x, z }); g.Solve(kc, "Joint", r); if (g.Use == null) return; if (pulls) { Apart(q, r, g, apart, pen, kc); if (r.New && !through) PullSplit(r, "Receiving member, pulled apart", apart, wide, tb, pen, Thread(p, pen), p, kc, b); }
            double free = (a.H - (q.Rows - 1) * q.A2) / 2; g.Distances(a, false, 1, q.A3, free, free, q.A1, q.A2, false, "First member", r); double other = (wide - (b.Upright ? (q.Columns - 1) * q.A1 : (q.Rows - 1) * q.A2)) / 2; g.Distances(b, b.Upright, -1, double.NaN, other, other, b.Upright ? q.A2 : q.A1, b.Upright ? q.A1 : q.A2, false, "Receiving member", r);
            double span = (q.Rows - 1) * q.A2; Split(r, "First member", V, a.B, a.H, free + span, kc, a, q.A3); if (b.Upright) Split(r, "Receiving member", N, Math.Min(tb, pen) * (q.Both ? 2 : 1), wide, other + (q.Columns - 1) * q.A1, kc, b); else Split(r, "Receiving member", V, Math.Min(tb, pen) * (q.Both ? 2 : 1), wide, other + span, kc, b); if (r.New && N > 1) { double bore = through ? p.Type == "Bolt" ? p.D + 1 : p.D : p.D; Net(r, "First member: net section", N, a.B * (a.H - q.Rows * bore), a, r.Kmod); Brittle(r, "First member", a, N, 1, a.B, q.Both, 0, q.Columns, q.Rows, q.A1, q.A2, q.A3, bore, p.D, true); }
            if (!q.Both) r.Notes.Add("The members lie beside each other, so the force also turns the joint about its own length; that is not checked."); r.Kser = Stiffness(r, p, a.RhoMean, b.RhoMean, q.Predrilled1, false, g.Planes, q.Columns, q.Rows, 90);
            for (int i = 0; i < g.At.Count; i++) { double[] t = g.At[i]; double z = t[1] - a.H / 2; r.Pins.Add(new JointPin { P = new[] { t[0], -a.B / 2 - (q.Both ? tb : 0), z }, Q = new[] { t[0], a.B / 2 + (through ? tb : pen), z }, D = p.D, Head = Head(p), HeadBoth = p.Type == "Bolt", Use = g.Use[i] }); }
        }

        /// <summary>
        /// Fully threaded screws at an angle through the end of the first member into the side of the receiving one. The tension screw hangs the end up;
        /// alone it presses the members together, in a crossed pair the second screw takes compression. Statics of a truss; friction is not counted.
        /// </summary>
        private static void Inclined(JointInput q, JointForce f, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; Fastener p = q.First; if (!p.Screw) throw new ArgumentException("Inclined screws need a fully threaded screw."); if (q.Angle < 30 || q.Angle > 60) throw new ArgumentException("The screws have to be between 30° and 60° to the first member."); if (!double.IsNaN(p.LThread) && p.LThread < 0.85 * p.L) r.Notes.Add(p.Id + " has only " + p.LThread.ToString("0") + " mm of thread. This joint is for fully threaded screws; the threaded part counts, at the point first.");
            double t = q.Angle * Math.PI / 180, s = Math.Sin(t), c = Math.Cos(t), half = p.L / 2, thread = double.IsNaN(p.LThread) ? p.L : p.LThread, atPoint = Math.Min(thread, half), atHead = Math.Max(0, thread - half), rise = q.Slope * Math.PI / 180, V = (f.V * Math.Cos(rise) - f.N * Math.Sin(rise)) * 1e3, N = (f.N * Math.Cos(rise) + f.V * Math.Sin(rise)) * 1e3, T, C, open = 0; int n = q.Columns; bool top = !b.Upright;
            // seen from the first member: the screw that hangs it up has its head in the receiving beam, or comes from below into a post
            double squeeze = !q.Crossed ? 0 : Pressed(r, q, Math.Min(a.RhoK, b.RhoK), Math.Min(q.Angle, 90 - q.Angle)); bool pair = q.Crossed && squeeze > 0; if (pair) { T = V / (2 * s) + N / (2 * c); C = V / (2 * s) - N / (2 * c); }
            else { T = Math.Abs(V) / s; if (!q.Crossed && V < -1) { Add(r, "Uplift", "", "kN", -V / 1e3, double.NaN, "One set of screws cannot hold the end down. Use crossed pairs.", false); T = 0; } C = 0; open = N - T * c; }
            Func<int, double> toB = way => b.Upright ? 90 - q.Angle : 90 - Math.Asin(Math.Min(1, Math.Abs(Math.Cos(t) * Math.Sin(q.Skew * Math.PI / 180) * Math.Cos(q.Slope2 * Math.PI / 180) - way * Math.Sin(t) * Math.Sin(q.Slope2 * Math.PI / 180)))) * 180 / Math.PI;   // the two screws of a pair cross a sloping beam at different angles
            Func<double, double> fold = x => { x = Math.Abs(x) % 180; return x > 90 ? 180 - x : x; }; double hangs = fold(q.Angle + q.Slope), other = fold(q.Angle - q.Slope), bT = toB(1), bC = toB(-1), ra = double.IsNaN(p.RhoA) ? 350 : p.RhoA, fax = double.IsNaN(p.Fax) ? 0 : p.Fax; if (!r.New && fax <= 0 && double.IsNaN(p.DInner)) throw new ArgumentException(p.Id + ": the list has neither f_ax,k nor a core diameter for this screw. Choose one with product values, or add them to fasteners.csv.");
            Func<bool, double, double, double> resist = (headInA, angleA, angleB) =>
            {
                JointMember head = headInA ? a : b, point = headInA ? b : a; double hAngle = headInA ? angleA : angleB, pAngle = headInA ? angleB : angleA, out1 = Hold(r, p, atPoint, point.RhoK, pAngle, true), in1 = atHead > 0 ? Hold(r, p, atHead, head.RhoK, hAngle, false) : 0, on1 = HeadOn(r, p, head); if (!double.IsNaN(on1)) in1 = Math.Max(in1, on1); return Math.Min(out1, in1);
            };
            Action<WorkStep> pulling = PairForceWork(V, N, q.Angle, pair, false, T / 1e3), pressing = PairForceWork(V, N, q.Angle, pair, true, C / 1e3); double ne = Many(r, p, n, true), steel = Tension(r, p), wood = ne * resist(!top, hangs, bT) * kc, press = pair ? ne * Math.Min(resist(true, other, bC), squeeze) * kc : 0; if (r.New) wood = Math.Min(wood, ne * steel * kc); Add(r, "Tension screws: out of the wood", JointDesign.C(r, "(8.40a)", "(11.1)") + ", n_ef " + ne.ToString("0.00"), "kN", Math.Max(0, T) / 1e3, wood / 1e3, "", false, ScrewsWork(r, T > 0 ? pulling : null, p, n, atPoint, atHead, top ? a : b, top ? b : a, top ? hangs : bT, top ? bT : hangs, null, 0, r.New ? Math.Min(steel, resist(!top, hangs, bT)) : resist(!top, hangs, bT), wood / 1e3)); Add(r, "Tension screws: steel", JointDesign.C(r, "(8.40c)", "(11.4), γ_M2"), "kN", Math.Max(0, T) / 1e3, ne * steel * kc / 1e3, double.IsNaN(steel) ? "The list has no f_tens,k for " + p.Id + "." : "", false, SteelWork(r, T > 0 ? pulling : null, p, n, ne * steel * kc / 1e3));
            if (pair) { Add(r, "Compression screws", q.Compression > 0 ? "declared" : "(11.2), buckling (11.5)", "kN", Math.Max(0, C) / 1e3, press / 1e3, "", false, ScrewsWork(r, q.Compression > 0 ? C > 0 ? pressing : null : (Action<WorkStep>)(s0 => { if (C > 0) pressing(s0); PressedSteps(s0, r, q, Math.Min(a.RhoK, b.RhoK), Math.Min(q.Angle, 90 - q.Angle)); }), p, n, atPoint, atHead, b, a, bC, other, q.Compression > 0 ? "F_c.decl" : "F_c.d", squeeze, Math.Min(resist(true, other, bC), squeeze), press / 1e3)); if (T < 0 || C < 0) { double pull = -Math.Min(T, C); bool flip = resist(true, other, bC) <= resist(!top, hangs, bT), first = T < C; double weak = Math.Min(resist(true, other, bC), resist(!top, hangs, bT)), rest = Math.Min(ne * weak * kc, ne * steel * kc) / 1e3; Action<WorkStep> back = s0 => { (first ? PairForceWork(V, N, q.Angle, pair, false, T / 1e3) : PairForceWork(V, N, q.Angle, pair, true, C / 1e3))(s0); s0("F_Ed = -(" + (first ? "T_Ed" : "C_Ed") + ")", "kN", "below 0: this set works the other way round", pull / 1e3, first ? "T_Ed" : "C_Ed", Math.Min(T, C) / 1e3); }; bool inA = flip || !top; Add(r, "Screws pulled the other way", JointDesign.C(r, "(8.40a)", "(11.1)"), "kN", pull / 1e3, rest, "", false, ScrewsWork(r, back, p, n, atPoint, atHead, inA ? b : a, inA ? a : b, flip ? bC : top ? hangs : bT, flip ? other : top ? bT : hangs, null, 0, r.New ? Math.Min(steel, weak) : weak, rest)); } }
            else { if (open > 1) Add(r, "Joint opens", "", "kN", open / 1e3, double.NaN, "The first member pulls away more than the screws press it on. Use a compression value for crossed pairs, or a plate.", false); if (q.Crossed) r.Notes.Add("The compression screws are not counted: enter what the approval of the screw gives for them."); }
            double tail = half * s, cog = half * s / 2, ab = half * c, z0 = tail; bool down = V >= 0;   // both heads are level with the surface they are driven from
            Slant g = Square(q) && (b.Upright || Math.Abs(q.Slope2) < 0.01) ? null : new Slant(q, half); if (g != null) r.Notes.Add("The screws stand in the upright plane through the first member, " + q.Angle.ToString("0") + "° from the horizontal, half of their length on each side of the face." + (g.Sunk > 2 * p.D ? " Their heads in the first member lie up to " + g.Sunk.ToString("0") + " mm below its surface: drive them in that far, or use longer ones." : ""));
            if (!b.Upright && T > 1) Rolling(r, "Receiving member", n, q.A2, 1, 0, atHead * s, p.D);
            double slip = pair ? 0 : Math.Max(0, T * c - N) * Math.Abs(Math.Tan(q.Skew * Math.PI / 180)) / 1e3; if (slip > 0.001) { JointForce more = new JointForce { Name = f.Name, Duration = f.Duration, N = f.N, V = f.V, Twist = f.Twist, Moment = f.Moment, Side = Math.Abs(f.Side) + slip }; f = more; r.Notes.Add("The face is not square to the first member, so it slides along the other one while the screws press it on. That force goes across the screws; friction is not counted. Crossed pairs do not need the pressure."); }
            if (r.New) { double lw = Math.Max(0, atPoint - p.D), eb = Math.Min(a.B, 2 * lw * Math.Tan(Math.PI / 12)), tip = 2 * tail - p.D * s; if (g == null) Split(r, "First member", V, eb, a.H, down ? tip : a.H - tail, kc, a, ab / 2); else Split(r, "First member", f.V * 1e3, eb, a.H, g.Split25(f.V >= 0, p.D, tip), kc, a, g.ToEnd); }   // 11.6.1: to the end of the thread
            else { if (g == null) Split(r, "First member", V, a.B, a.H, down == top ? z0 + cog : a.H - z0 + cog, kc); else Split(r, "First member", f.V * 1e3, a.B, a.H, g.Split04(f.V >= 0), kc); if (top) Split(r, "Receiving member", V, Math.Min(ab, b.Into), b.Face, down ? b.Face - z0 + cog : z0 + cog, kc); }
            string tab = JointDesign.C(r, "Table 8.6", "Table 11.22"); double[] gap = Pull(r, p, q.Predrilled1); double wideA = (a.B - (n - 1) * q.A2 - (q.Crossed ? q.A2 / 2 : 0)) / 2; if (n > 1) Add(r, "Between the screws, a2", tab, "mm", gap[1], q.A2, "", true); Add(r, "First member: to the side, a2,CG", tab, "mm", gap[2], wideA, "", true); if (b.Upright) Add(r, "Receiving member: to the side, a2,CG", tab, "mm", gap[2], g == null ? wideA + (b.Face - a.B) / 2 : g.Beside(0.5), "", true); if (b.Upright && g != null) Add(r, "Receiving member: wood around the point", "point 4 d inside", "mm", 4 * p.D, g.Beside(1), "", true);
            Add(r, "First member: thread to the end, a1,CG", q.EndFactor == 10 ? tab : "as entered, " + q.EndFactor.ToString("0.#") + " d", "mm", q.EndFactor * p.D, g == null ? half * c / 2 : g.ToEnd, "Measured from the middle of the thread, along the grain.", true); Add(r, "First member: depth for the screw", "point 4 d inside", "mm", g == null ? p.L * s + 4 * p.D : g.Depth(4 * p.D), a.H, "", true); Add(r, "Receiving member: thickness for the screw", "", "mm", g == null ? ab : g.Into, b.Into, "", true);
            Add(r, "Thread at the point", JointDesign.C(r, "8.7.2(3)", "Table 11.15"), "mm", 6 * p.D, atPoint, "", true); Add(r, "Thickness of the members", JointDesign.C(r, tab, "Table 11.15"), "mm", 12 * p.D, Math.Min(a.B, top ? b.Into : Math.Min(b.Into, b.Face)), "", true);
            double useT = T > 0 ? T / Math.Min(wood, double.IsNaN(steel) ? wood : ne * steel * kc) : 0, useC = pair && C > 0 ? C / press : double.NaN; int i2 = 0; if (Math.Abs(f.Side) > 0.001) Across(q, f, r, n * (pair ? 2 : 1), half, Math.Max(useT, double.IsNaN(useC) ? 0 : useC), kc);
            if (g != null) { foreach (Slant.Screw w in g.All) r.Pins.Add(new JointPin { P = g.Drawn(w.Head), Q = g.Drawn(w.Point), D = p.D, Head = Head(p), Use = w.Hangs ? useT : useC }); return; }
            foreach (double y in Line(n, q.A2))
            {
                double shift = q.Crossed ? q.A2 / 4 : 0, y0 = y - shift; i2++; double[] in1 = top ? new[] { -ab, y0, 0 } : new[] { ab, y0, -a.H }, on = top ? new[] { ab, y0, -2 * tail } : new[] { -ab, y0, -a.H + 2 * tail }; r.Pins.Add(new JointPin { P = in1, Q = on, D = p.D, Head = Head(p), Use = useT });
                if (q.Crossed) { double y1 = y + shift; r.Pins.Add(new JointPin { P = new[] { ab, y1, 0 }, Q = new[] { -ab, y1, -2 * tail }, D = p.D, Head = Head(p), Use = useC }); }
            }
        }

        /// <summary>The first member rests on the receiving one: bearing of both, notch, and screws from above against uplift and sliding.</summary>
        private static void OnTop(JointInput q, JointForce f, double k, double kc, JointResult r)
        {
            JointMember a = q.A, b = q.B; JointForce flat = a.Upright ? f : Turned(q, f); double level = Math.Sqrt(flat.N * flat.N + flat.Side * flat.Side), down = (a.Upright ? -f.N : flat.V) * 1e3, slide = (a.Upright ? Math.Sqrt(f.V * f.V + f.Side * f.Side) : level) * 1e3, rise = a.Upright ? 0 : Math.Abs(q.Slope), cut = a.Upright ? 0 : Math.Max(q.Notch, q.Rest * Math.Sin(rise * Math.PI / 180)), rest = a.Upright ? b.Upright ? Math.Min(a.H, b.Into) : a.H : q.Rest, hef = a.H - cut, wide = b.Upright ? Math.Min(a.B, b.Face) : a.B; if (!a.Upright && rest > b.Into + 1e-6) throw new ArgumentException("The first member rests on more than the receiving one is thick (" + b.Into.ToString("0") + " mm)."); if (hef <= 0) throw new ArgumentException("The notch is deeper than the member."); if (rise > 0.5) r.Notes.Add("The sloping member sits with a level cut of " + (q.Rest * Math.Sin(rise * Math.PI / 180)).ToString("0") + " mm into its depth." + (cut > a.H / 3 ? " That is more than a third of its depth." : ""));
            if (down > 0)
            {
                Func<double, double, double, double> strength = (v, area, gm) => v * area * k / gm;
                if (a.Upright) Add(r, "First member: end grain", JointDesign.C(r, "(6.2)", "(8.4)"), "kN", down / 1e3, strength(a.Fc, b.Upright ? wide * rest : a.B * a.H, a.GammaM) / 1e3, double.IsNaN(a.Fc) ? "The material has no f_c,0,k." : "", false, PressWork(r, "f_c.0.k", a.Fc, 1, b.Upright ? wide : a.B, b.Upright ? rest : a.H, a.GammaM, JointDesign.C(r, "(6.2)", "(8.4)"), strength(a.Fc, b.Upright ? wide * rest : a.B * a.H, a.GammaM) / 1e3));
                else if (rise > 0.5 && r.New) { double fs = Slanted(a, 90 - rise, ConnectionMath25.BearingMaterial(a.Lvl)), rd = strength(fs, wide * rest, a.GammaM) / 1e3; Add(r, "First member: bearing", (a.Lvl ? "(8.20)" : "(8.19)") + " at " + (90 - rise).ToString("0") + "°", "kN", down / 1e3, rd, double.IsNaN(fs) ? "The material has no f_c,0,k or f_c,90,k." : "", false, PressWork(r, "f_c.alpha.k", fs, 1, wide, rest, a.GammaM, "", rd, s => SlantedSteps(s, a, 90 - rise, ConnectionMath25.BearingMaterial(a.Lvl)))); }
                else if (r.New) Bearing25(r, "First member", a, down, rest, wide, double.IsNaN(a.Length) ? 1e9 : Math.Max(0, a.Length - rest), q.Behind, 2, a.B, hef, k);
                else if (rise > 0.5) Add(r, "First member: bearing", "(6.16) at " + (90 - rise).ToString("0") + "°", "kN", down / 1e3, strength(AtAngle(a.Fc, a.Fc90, 90 - rise), wide * rest, a.GammaM) / 1e3, double.IsNaN(a.Fc90) || double.IsNaN(a.Fc) ? "The material has no f_c,0,k or f_c,90,k." : "", false, PressWork(r, "f_c.alpha.k", AtAngle(a.Fc, a.Fc90, 90 - rise), 1, wide, rest, a.GammaM, "", strength(AtAngle(a.Fc, a.Fc90, 90 - rise), wide * rest, a.GammaM) / 1e3, AngleWork(a.Fc, a.Fc90, 90 - rise)));
                else { double l1 = double.IsNaN(a.Length) ? 1e9 : a.Length - rest, le = ConnectionMath.BearingLength(rest, q.Behind, l1, false), kc90 = ConnectionMath.BearingFactor(a.Glulam, false, a.H, rest, l1); if (a.Lvl) kc90 = 1; Add(r, "First member: bearing", "(6.3), k_c,90 " + kc90.ToString("0.##") + ", l_ef " + le.ToString("0") + " mm", "kN", down / 1e3, strength(kc90 * a.Fc90, wide * le, a.GammaM) / 1e3, double.IsNaN(a.Fc90) ? "The material has no f_c,90,k." : "", false, PressWork(r, "f_c.90.k", a.Fc90, kc90, wide, le, a.GammaM, "(6.3)", strength(kc90 * a.Fc90, wide * le, a.GammaM) / 1e3, l1 >= 60 && l1 >= 2 * rest ? LengthWork(rest, q.Behind, le) : null)); }
                if (b.Upright) Add(r, "Receiving member: end grain", JointDesign.C(r, "(6.2)", "(8.4)"), "kN", down / 1e3, strength(b.Fc, wide * rest, b.GammaM) / 1e3, double.IsNaN(b.Fc) ? "The material has no f_c,0,k." : "", false, PressWork(r, "f_c.0.k", b.Fc, 1, wide, rest, b.GammaM, JointDesign.C(r, "(6.2)", "(8.4)"), strength(b.Fc, wide * rest, b.GammaM) / 1e3));
                else if (r.New) Bearing25(r, "Receiving member", b, down, a.B, a.Upright ? Math.Min(a.H, b.Into) : rest, 1e9, 1e9, a.Upright ? 0 : 1, b.Into, b.Face, k);
                else { double along = a.B, across = a.Upright ? Math.Min(a.H, b.Face) : rest; Add(r, "Receiving member: bearing", "(6.3), k_c,90 1", "kN", down / 1e3, strength(b.Fc90, (along + 60) * across, b.GammaM) / 1e3, double.IsNaN(b.Fc90) ? "The material has no f_c,90,k." : "", false, PressWork(r, "f_c.90.k", b.Fc90, 1, across, along + 60, b.GammaM, "(6.3), l = width + 2 x 30", strength(b.Fc90, (along + 60) * across, b.GammaM) / 1e3)); }
            }
            if (!a.Upright && down > 0 && r.New) Shear25(r, a, down, hef, q.NotchTo, cut > 0, k);
            else if (!a.Upright && down > 0)
            {
                double kcr = a.Lvl ? 1 : 0.67, kv = ConnectionMath.NotchFactor(a.Lvl ? 4.5 : a.Glulam ? 6.5 : 5, a.H, hef, q.NotchTo, 0); string none = double.IsNaN(a.Fv) ? "The material has no f_v,k." : "";
                Add(r, cut > 0 ? "First member: notch" : "First member: shear", cut > 0 ? "(6.60), k_v " + kv.ToString("0.00") : "(6.13)", "kN", down / 1e3, kv * a.Fv * kcr * a.B * hef / 1.5 * k / a.GammaM / 1e3, none, false, ShearAtNotchWork(r, a, hef, q.NotchTo, kcr, cut > 0, kv * a.Fv * kcr * a.B * hef / 1.5 * k / a.GammaM / 1e3));
            }
            Fastener p = q.First; int n = q.Rows * q.Columns; if (p == null) { if (down < -1 || Math.Abs(slide) > 1) Add(r, "Uplift or sliding", "", "kN", Math.Max(-down, Math.Abs(slide)) / 1e3, double.NaN, "There are no screws to hold it.", false); return; }
            double pen = p.L - hef; bool hold = p.Screw && !b.Upright && !a.Upright && pen > 0; if (down < -1 || Math.Abs(slide) > 1)
            {
                if (!hold) { Add(r, "Uplift or sliding", "", "kN", Math.Max(-down, Math.Abs(slide)) / 1e3, double.NaN, !p.Screw ? "Choose screws for it." : b.Upright || a.Upright ? "Screws in end grain are not covered here. Use a plate or a splice." : p.Id + " does not reach the receiving member.", false); return; }
                double thread = Thread(p, pen), one = Axial(r, p, pen, thread, b.RhoK, 90, a.RhoK, hef, a.Fc90, 0, false, a.Lvl), up = down < -1 ? -down / (one * Many(r, p, n, true) * kc) : 0, side = 0; string mode0 = ""; Action<WorkStep> axial0 = AxialWork(r, p, pen, thread, b.RhoK, 90, a.RhoK, hef, a.Fc90, 0, false, a.Lvl);
                if (down < -1) Add(r, "Screws: uplift", JointDesign.C(r, "(8.38), (8.40)", "(11.1)"), "kN", -down / 1e3, one * Many(r, p, n, true) * kc / 1e3, double.IsNaN(one) ? "No withdrawal, head or tension value for " + p.Id + " in the list, or less than 6 d in the wood." : "", false, UpliftWork(r, p, axial0, one, n, one * Many(r, p, n, true) * kc / 1e3));
                if (Math.Abs(slide) > 1) { ShearInput across = new ShearInput { New = r.New, Lvl1 = a.Lvl, Lvl2 = b.Lvl, Predrilled = r.New && q.Predrilled1, Joint = ShearJoint.TimberTimber, Kind = FastenerKind.Screw, D = Dia(r, p), T1 = hef, T2 = pen, Rho1 = a.RhoK, Rho2 = b.RhoK, Angle1 = 0, Angle2 = 90, Fu = Fu(p), My = Bend(r, p), FaxRk = double.IsNaN(one) || r.New && down < -1 ? 0 : one }; ShearResult sh = ConnectionMath.Shear(across); mode0 = sh.Mode; double rk = sh.Rk * Lone(r, p, n); double ne = q.Columns > 1 ? InRow(r, p, q.Columns, q.A1, 0, q.Predrilled1, LvlThick(a, b)) : 1; side = Math.Abs(slide) / (q.Rows * ne * rk * kc); Add(r, "Screws: sliding", JointDesign.C(r, "(8.6)", "(11.13)") + ", n_ef " + ne.ToString("0.00") + " of " + q.Columns, "kN", slide / 1e3, q.Rows * ne * rk * kc / 1e3, "", false, SlideWork(r, q, across, axial0, q.Rows * ne * rk * kc / 1e3)); }
                if (up > 0 && side > 0) { double pw = Power(r, p, mode0), sum = Sum(up, side, pw); Add(r, "Screws: uplift and sliding", Rule(r, pw), "", sum, 1, "", false, SumWork(up, side, pw, sum, Rule(r, pw))); }
            }
            if (hold)
            {
                if (down < -1 && !b.Upright) Rolling(r, "Receiving member", q.Rows, q.A2, q.Columns, q.A1, Used(r, p, Thread(p, pen), true), p.D);
                if (r.New && down < -1) PullSplit(r, "Receiving member, uplift", -down, b.Into, b.Face, pen, Thread(p, pen), p, kc, b); double band = (q.Columns - 1) * q.A1, wideA = (q.Rows - 1) * q.A2;
                Split(r, "Receiving member, across", Math.Abs(flat.N) * 1e3, pen, b.Into, Math.Max(rest / 2 + band / 2, b.Into - rest / 2 + band / 2), kc, b); Split(r, "First member, sideways", Math.Abs(flat.Side) * 1e3, hef, a.B, (a.B + wideA) / 2, kc, a, q.Behind + (rest - band) / 2);
                if (r.New && n > 1) Brittle(r, "First member, pulled", a, (f.N * Math.Cos(q.Slope * Math.PI / 180) + f.V * Math.Sin(q.Slope * Math.PI / 180)) * 1e3, 1, hef, false, 0, q.Columns, q.Rows, q.A1, q.A2, q.Behind + (rest - band) / 2, p.D, p.D, true);   // level pull, against the end behind the screws
            }
            if (!hold) return; Penetration(r, "Receiving member", p, pen); JointSpacing z = Gaps(r, p, Math.Max(a.RhoK, r.New ? b.RhoK : 0), 0, q.Predrilled1, a.Lvl || b.Lvl, false); string tables = JointDesign.C(r, "Tables 8.2, 8.4, 8.6", "Tables 11.16, 11.22"); if (q.Columns > 1) Add(r, "First member: along the grain, a1", tables, "mm", Math.Max(z.Along, 7 * p.D), q.A1, "", true); if (q.Rows > 1) Add(r, "First member: across the grain, a2", tables, "mm", Math.Max(z.Across, 5 * p.D), q.A2, "", true); Add(r, "First member: to the edge", tables, "mm", Math.Max(z.EdgeFree, 4 * p.D), (a.B - (q.Rows - 1) * q.A2) / 2, "", true); double room = (Math.Min(rest, b.Into) - (q.Columns - 1) * q.A1) / 2; Add(r, "Receiving member: to the edge", tables, "mm", Math.Max(z.EdgeLoaded, 4 * p.D), room, "", true);
            foreach (double y in Line(q.Rows, q.A2)) foreach (double x in Line(q.Columns, q.A1)) r.Pins.Add(new JointPin { P = new[] { x - rest / 2, y, a.H - q.Notch }, Q = new[] { x - rest / 2, y, a.H - q.Notch - p.L }, D = p.D, Head = Head(p), Use = r.Rows.Where(w => w.Row.Name.StartsWith("Screws") && w.Row.Done).Select(w => w.Row.Eta).DefaultIfEmpty(0).Max() });
        }

        // ------------------------------------------------------------------ over all combinations

        /// <summary>The largest use of every check over the forces, with the force it comes from; open checks win over calculated ones.</summary>
        public static List<KeyValuePair<JointRow, JointForce>> Worst(JointInput q, IList<JointForce> forces, List<string> notes, out JointResult picture)
        {
            List<string> order = new List<string>(); Dictionary<string, KeyValuePair<JointRow, JointForce>> worst = new Dictionary<string, KeyValuePair<JointRow, JointForce>>(); picture = null; double most = -1;
            foreach (JointForce f in forces.SelectMany(x => BothWays(q, x)))
            {
                JointResult r = Check(q, f); double eta = r.Rows.Where(x => x.Row.Done && !x.Distance).Select(x => x.Row.Eta).DefaultIfEmpty(0).Max(); if (eta > most) { most = eta; picture = r; } foreach (string n in r.Notes) if (!notes.Contains(n)) notes.Add(n);
                foreach (JointRow x in r.Rows) { KeyValuePair<JointRow, JointForce> was; if (!worst.TryGetValue(x.Row.Name, out was)) order.Add(x.Row.Name); else if (x.Row.Done ? !was.Key.Row.Done || was.Key.Row.Eta >= x.Row.Eta : !was.Key.Row.Done && was.Key.Row.Ed >= x.Row.Ed) continue; worst[x.Row.Name] = new KeyValuePair<JointRow, JointForce>(x, f); }
            }
            if (q.Kind != JointKind.Butt) Rest(forces, notes); return order.Select(n => worst[n]).ToList();
        }

        /// <summary>Raises spacings and end distance to the smallest allowed ones, rounded up to 5 mm. Edges follow from the sizes of the members and may still fail.</summary>
        public static JointInput Tight(JointInput q, IList<JointForce> forces)
        {
            JointInput t = q.Copy(); List<string> notes = new List<string>(); JointResult p; Func<double, double> up = v => Math.Ceiling((v - 1e-6) / 5) * 5;
            if (t.Kind == JointKind.Bolts)
            {
                t.Layers = t.Layers.Select(l => l.Copy()).ToList(); Func<string, double> most = what => Worst(t, forces, notes, out p).Where(x => x.Key.Distance && x.Key.Row.Name.EndsWith(what)).Select(x => x.Key.Row.Eta).DefaultIfEmpty(0).Max();
                for (t.A1 = t.A2 = up(3 * t.First.D); t.A1 < 8 * t.First.D && most("between the bolts") > 1; ) t.A1 = t.A2 = t.A1 + 5; List<JointRow> ends = Worst(t, forces, notes, out p).Select(x => x.Key).ToList(); foreach (JointLayer l in t.Layers) { JointRow e = ends.FirstOrDefault(x => x.Row.Name == l.Name + ": to the end, a3"); if (e != null) l.End = up(e.Row.Ed); } return t;
            }
            if (t.Kind == JointKind.Plates)
            {
                t.Layers = t.Layers.Select(l => l.Copy()).ToList(); t.E1 = t.E2 = 0;
                for (int pass = 0; pass < 4; pass++)
                {
                    List<JointRow> d = Worst(t, forces, notes, out p).Select(x => x.Key).Where(x => x.Distance).ToList(); Func<string, double> need = what => d.Where(x => x.Row.Name.EndsWith(what)).Select(x => x.Row.Ed).DefaultIfEmpty(0).Max(); double a1 = need(", a1"), a2 = need(", a2"); if (a1 > 0) t.A1 = up(a1); if (a2 > 0) t.A2 = up(a2); foreach (JointLayer l in t.Layers) { JointRow e = d.FirstOrDefault(x => x.Row.Name == l.Name + ": to the end, a3"); if (e != null) l.End = up(e.Row.Ed); }
                }
                return t;
            }
            if (t.Kind == JointKind.Butt)
            {
                double lean = t.Layout == ScrewLayout.Straight ? 1 : Math.Sin(t.Angle * Math.PI / 180); for (int pass = 0; pass < 2; pass++) { List<JointRow> d = Worst(t, forces, notes, out p).Select(x => x.Key).Where(x => x.Distance).ToList(); Func<string, double> need = who => d.Where(x => x.Row.Name.StartsWith(who)).Select(x => x.Row.Ed).DefaultIfEmpty(0).Max(); double a1 = need("Between the rows"), a2 = need("Beside each other"); if (a1 > 0) t.A1 = up(a1 / lean); if (a2 > 0) t.A2 = up(a2); } return t;
            }
            for (int pass = 0; pass < 3; pass++)
            {
                List<JointRow> d = Worst(t, forces, notes, out p).Select(x => x.Key).Where(x => x.Distance).ToList(); Func<string, string, double> need = (who, what) => d.Where(x => x.Row.Name.StartsWith(who) && x.Row.Name.Contains(what)).Select(x => x.Row.Ed).DefaultIfEmpty(0).Max(); bool second = t.Kind == JointKind.PlateInside || t.Kind == JointKind.Angles || t.Kind == JointKind.Hanger, turned = t.B != null && t.B.Upright;
                string one = t.Kind == JointKind.HoldDown ? "Stud" : "First member"; double a1 = need(one, "a1"), a2 = need(one, "a2"), a3 = need(one, "a3"); if (t.Kind == JointKind.InclinedScrews) { a1 = 0; a2 = need("Between", "a2"); a3 = 0; } if (t.Kind == JointKind.SideBySide) { a1 = Math.Max(a1, need("Receiving", turned ? "a2" : "a1")); a2 = Math.Max(a2, need("Receiving", turned ? "a1" : "a2")); }
                double clear = need("Steel", "clear"); if (a1 > 0) t.A1 = up(a1); if (a2 > 0) t.A2 = up(a2); if (a3 > 0) t.A3 = up(a3); if (second) { double b1 = need("Receiving", "a1"), b2 = need("Receiving", "a2"); if (turned) { if (b1 > 0) t.Up2 = up(b1); if (b2 > 0) t.Side2 = up(b2); } else { if (b1 > 0) t.Side2 = up(b1); if (b2 > 0) t.Up2 = up(b2); } if (clear > t.Side2) t.Side2 = up(clear); }
            }
            return t;
        }
    }
}
