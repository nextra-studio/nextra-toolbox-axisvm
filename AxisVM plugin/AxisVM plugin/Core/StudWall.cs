using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>What holds the foot of an end stud down: fasteners into the stud, and the rod or anchor below them.</summary>
    public sealed class HoldDown
    {
        /// <summary>kN/m. Tension; NaN: rigid.</summary>
        public double Tension = double.NaN;
        /// <summary>kN/m. The other end stud pressing on the rail; NaN: rigid.</summary>
        public double Compression = double.NaN;
        /// <summary>For the report: what Tension was made from. Null: it was typed.</summary>
        public Fastener Pin; public int N; public double Rho, K, Rod, RodLength;

        /// <summary>From the fasteners in the stud (mean density rho) and the rod.</summary>
        public static HoldDown From(Fastener pin, int n, double rho, SlipFor use, int serviceClass, double rod, double length)
        {
            double k = Slip.Of(pin.Kser(rho, rho), use, 0, Creep.Of(0, serviceClass)); return new HoldDown { Pin = pin, N = n, Rho = rho, K = k, Rod = rod, RodLength = length, Tension = Of(n, k, rod, length) };
        }

        /// <summary>n fasteners through a steel plate (twice K_ser, EN 1995-1-1:2025 11.3.8.2(5)) in series with a steel rod. N/mm, mm; kN/m out. rod 0: no rod.</summary>
        public static double Of(int n, double k, double rod, double length)
        {
            double f = 1 / (n * 2 * k); if (rod > 0 && length > 0) f += length / (210000 * StressArea(rod)); return 1 / f;
        }
        /// <summary>Tensile stress area of a metric thread, mm² (ISO 898-1); 0.74 of the shank for sizes that are not in the list.</summary>
        public static double StressArea(double d)
        {
            double[] size = { 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 27, 30 }, area = { 20.1, 36.6, 58, 84.3, 115, 157, 192, 245, 303, 353, 459, 561 }; int i = Array.IndexOf(size, d); return i >= 0 ? area[i] : 0.74 * Math.PI * d * d / 4;
        }
        /// <summary>1/k of the wall top from both feet, m/kN: the wall turns as one piece.</summary>
        internal double Flex(double b, double h) { return h * h / (b * b) * ((double.IsNaN(Tension) ? 0 : 1 / Tension) + (double.IsNaN(Compression) ? 0 : 1 / Compression)); }
        /// <summary>One linear spring for both directions under each end stud: together they turn the wall as much as tension at one and compression at the other end.</summary>
        internal double Spring { get { double f = ((double.IsNaN(Tension) ? 0 : 1 / Tension) + (double.IsNaN(Compression) ? 0 : 1 / Compression)) / 2; return f > 0 ? 1 / f : double.NaN; } }
    }

    /// <summary>A sheathed stud wall without openings, seen as one brace. m, mm for spacings and thickness, N/mm per fastener, kN/m out.</summary>
    public sealed class StudWall
    {
        public double B, H, SheetWidth = 1.2, StudSpacing = 0.6, T = 12, G = 1080, K = 500, AtEdges = 150, Inside = 300; public int Sides = 1; public HoldDown Foot = new HoldDown();

        /// <summary>Sway of the top per kN, m/kN, part by part.</summary>
        public double FromFasteners, FromSheet, FromFoot;
        /// <summary>kN/m: of the sheathing alone, and with the feet.</summary>
        public double Racking { get { return 1 / (FromFasteners + FromSheet); } }
        public double Total { get { return 1 / (FromFasteners + FromSheet + FromFoot); } }
        public double Diagonal { get { return Math.Sqrt(B * B + H * H); } }
        /// <summary>kN. EA of one diagonal that gives the wall the sway stiffness k: k = EA cos² / L.</summary>
        public double EA(double k) { return k * Math.Pow(Diagonal, 3) / (B * B); }

        public List<double> Sheets { get { List<double> x = new List<double>(); for (int i = 0; i * SheetWidth < B - 0.02; i++) x.Add(i * SheetWidth); x.Add(B); return x; } }
        public List<double> Studs { get { List<double> x = new List<double>(); for (int i = 0; i * StudSpacing < B - 0.02; i++) x.Add(i * StudSpacing); x.Add(B); foreach (double s in Sheets) if (!x.Any(y => Math.Abs(y - s) < 1e-6)) x.Add(s); x.Sort(); return x; } }

        /// <summary>Fasteners of one sheet from its centre: the four edges, corners once, and the studs inside it.</summary>
        public static List<double[]> Points(double b, double h, double edge, double inside, IEnumerable<double> studs)
        {
            List<double[]> p = new List<double[]>(); int nb = Math.Max(1, (int)Math.Round(b * 1000 / edge)), nh = Math.Max(1, (int)Math.Round(h * 1000 / edge)), ni = Math.Max(1, (int)Math.Round(h * 1000 / inside));
            for (int i = 0; i <= nb; i++) foreach (double z in new[] { -h / 2, h / 2 }) p.Add(new[] { -b / 2 + i * b / nb, z }); for (int j = 1; j < nh; j++) foreach (double x in new[] { -b / 2, b / 2 }) p.Add(new[] { x, -h / 2 + j * h / nh });
            foreach (double u in studs) for (int j = 1; j < ni; j++) p.Add(new[] { u - b / 2, -h / 2 + j * h / ni }); return p;
        }

        /// <summary>
        /// Rigid sheet on a hinged frame (Källsner and Girhammar, elastic): the sheet turns until the energy in the fasteners is smallest, k = K Sx Sz / ((Sx + Sz) h²),
        /// Sx = Σ x², Sz = Σ z² of the fasteners about its centre. In series with the shear of the sheet, h / (G t b). Sheets and sides stand beside each other.
        /// </summary>
        public StudWall Solve()
        {
            foreach (double v in new[] { B, H, SheetWidth, StudSpacing, T, G, K, AtEdges, Inside }) if (!(v > 0)) throw new ArgumentException("Every size, spacing and stiffness of the wall must be above 0."); double k = 0, slip = 0, shear = 0; List<double> cuts = Sheets, studs = Studs;
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double a = cuts[i], b = cuts[i + 1] - a; List<double[]> p = Points(b, H, AtEdges, Inside, studs.Where(u => u > a + 1e-6 && u < a + b - 1e-6).Select(u => u - a)); double sx = p.Sum(q => q[0] * q[0]), sz = p.Sum(q => q[1] * q[1]);
                double f = (sx + sz) * H * H / (K * sx * sz), s = H * 1000 / (G * T * b * 1000), one = 1 / (f + s); k += one; slip += one * one * f; shear += one * one * s;   // the shares of a sheet count with the load it takes
            }
            k *= Sides; FromFasteners = slip * Sides / (k * k); FromSheet = shear * Sides / (k * k); FromFoot = Foot.Flex(B, H); return this;
        }
    }
}
