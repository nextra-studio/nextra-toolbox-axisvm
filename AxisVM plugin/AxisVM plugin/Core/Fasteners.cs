using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>A nail, screw, bolt or dowel: mm, N/mm², N, Nmm. NaN where nothing is declared; then Eurocode 5 is used.</summary>
    public sealed class Fastener
    {
        public string Id = "", Type = "", Shank = "", Source = "", Status = "";
        public double D, L, DInner = double.NaN, DHead = double.NaN, LThread = double.NaN, Fu = double.NaN, My = double.NaN, Fax = double.NaN, Fhead = double.NaN, RhoA = double.NaN, Ftens = double.NaN;
        public bool Nail { get { return Type == "Nail"; } }
        public bool Screw { get { return Type == "Screw"; } }
        /// <summary>The list says that these values still have to be compared with the product.</summary>
        public bool Unverified { get { return Status == "VERIFY" || Status == "TEMPLATE"; } }
        public override string ToString() { return Id + (Unverified ? "  (check its values)" : ""); }

        /// <summary>Inner thread diameter of a screw in mm: from the list, or the simplification of EN 1995-1-1:2025, 11.2.3.6. Other fasteners: d.</summary>
        public double Inner { get { return !Screw ? D : !double.IsNaN(DInner) ? DInner : D * (D <= 5 ? 0.6 : D <= 10 ? 0.65 : D <= 14 ? 0.6 : 0.75); } }

        /// <summary>Slip modulus K_SLS,v per fastener and shear plane in N/mm, EN 1995-1-1:2025 Table 11.12. Mean densities, (11.27). Nails: the same value with and without pre-drilling, on the safe side.</summary>
        public double Kser(double rho1, double rho2)
        {
            double rho = Math.Sqrt(rho1 * rho2); return Nail ? Math.Pow(rho, 1.5) * Math.Pow(D, 0.8) / 30 : 60 * Math.Pow(Inner, 1.7) * Math.Pow(rho / 420, 1.1);
        }

        /// <summary>K_ser of EN 1995-1-1:2004, Table 7.1, for the checks that follow that edition.</summary>
        public double Kser2004(double rho1, double rho2, bool predrilled)
        {
            double r = Math.Pow(Math.Sqrt(rho1 * rho2), 1.5); return Nail && !predrilled ? r * Math.Pow(D, 0.8) / 30 : r * D / 23;
        }
    }

    public enum SlipFor { Serviceability, Final, Strength }

    /// <summary>From one fastener to a line of them.</summary>
    public static class Slip
    {
        /// <summary>N/mm. Final: K_ser / (1 + k), k = 2 √(kdef1 kdef2), (5.2) and (4.3); strength: K_ser / 1.5, (4.4) of EN 1995-1-1:2025.</summary>
        public static double Of(double kser, SlipFor use, double kdef1, double kdef2) { return use == SlipFor.Strength ? kser * 2 / 3 : use == SlipFor.Final ? kser / (1 + 2 * Math.Sqrt(kdef1 * kdef2)) : kser; }
        /// <summary>kN/m per metre from N/mm per fastener, rows and spacing in mm.</summary>
        public static double PerMetre(double k, int rows, double spacing) { return k * rows / (spacing / 1000); }
    }

    /// <summary>All that decides the slip of a line of fasteners, kept for the report. mm, N/mm, kg/m³.</summary>
    public sealed class SlipBasis
    {
        /// <summary>null: OwnK was typed.</summary>
        public Fastener Pin; public double OwnK = double.NaN, RhoSheet, RhoWood, Thickness, AtEdges, Inside, K; public int SheetKind, ServiceClass = 1, Rows = 1; public SlipFor Use; public string Sheet = "", Wood = "";
    }

    /// <summary>Creep factors kdef, EN 1995-1-1:2025 Table 5.5. NaN: not allowed in that service class.</summary>
    public static class Creep
    {
        public static readonly string[] Kinds = { "Timber, glulam, LVL", "OSB/3, OSB/4", "OSB/2", "Plywood", "Particle board P5", "Steel" };
        private static readonly double[][] Values = { new[] { 0.6, 0.8, 2.0 }, new[] { 1.5, 2.25, double.NaN }, new[] { 2.25, double.NaN, double.NaN }, new[] { 0.8, 1.0, 2.5 }, new[] { 2.25, 3.0, double.NaN }, new[] { 0.0, 0, 0 } };
        public static double Of(int kind, int serviceClass) { return Values[kind][serviceClass - 1]; }
        /// <summary>The kind a material name points to: "OSB3-18" is OSB/3.</summary>
        public static int KindOf(string material)
        {
            string s = (material ?? "").Replace(" ", "").Replace("/", "").ToUpperInvariant();
            return s.StartsWith("OSB2") ? 2 : s.Contains("OSB") ? 1 : s.Contains("PLY") ? 3 : s.Contains("PARTICLE") || s.Contains("SPANO") || s == "P5" ? 4 : s.StartsWith("S2") || s.StartsWith("S3") || s.StartsWith("S4") ? 5 : 0;
        }
    }

    /// <summary>The list to choose from: usual sizes, and fasteners.csv on this PC with the values of real products.</summary>
    public static class Fasteners
    {
        public static string File { get { return Path.Combine(JoistTables.Folder, "fasteners.csv"); } }

        /// <summary>Sizes only. Strengths follow from Eurocode 5; a head or a thread that matters has to be declared by the product.</summary>
        private static readonly string Usual =
            "Nail smooth 2.5x50 2.8x50 2.8x65 3.1x65 3.1x75 3.1x80 3.1x90 3.4x90 3.8x100 4x100 4.2x110 4.6x130 5x140 6x180;" +
            "Nail ring 2.5x50 2.8x50 2.8x65 3.1x65 3.1x75 3.1x90 4x40 4x50 4x60 6x60 6x80;" +
            "Screw thread 4x40 4x50 4x60 4.5x50 4.5x60 4.5x70 5x50 5x60 5x70 5x80 5x100 5x120 6x60 6x80 6x100 6x120 6x140 6x160 6x180 6x200 6x240 8x80 8x100 8x120 8x140 8x160 8x180 8x200 8x240 8x280 8x300 8x340 8x400 10x100 10x120 10x160 10x200 10x240 10x280 10x320 10x360 10x400 12x120 12x160 12x200 12x240 12x300 12x400;" +
            "Bolt 4.6 8x0 10x0 12x0 16x0 20x0 24x0 30x0;Bolt 8.8 8x0 10x0 12x0 16x0 20x0 24x0 30x0;Dowel S235 8x0 10x0 12x0 16x0 20x0 24x0;Dowel S355 8x0 10x0 12x0 16x0 20x0 24x0";

        public static List<Fastener> Load()
        {
            List<Fastener> all = System.IO.File.Exists(File) ? Read(File) : new List<Fastener>();
            foreach (string group in Usual.Split(';'))
            {
                string[] w = group.Split(' ');
                foreach (string size in w.Skip(2))
                {
                    string[] p = size.Split('x'); double d = double.Parse(p[0], CultureInfo.InvariantCulture), l = double.Parse(p[1], CultureInfo.InvariantCulture); bool nail = w[0] == "Nail", screw = w[0] == "Screw";
                    Fastener f = new Fastener { Type = w[0], Shank = nail || screw ? w[1] : "smooth", D = d, L = l, Source = nail || screw ? "size only; strengths by EN 1995-1-1" : w[1], Status = "SIZE" };
                    f.Id = nail ? "Nail " + size + (w[1] == "ring" ? " ring" : "") : screw ? "Screw " + size : w[0] == "Bolt" ? "Bolt M" + p[0] + " " + w[1] : "Dowel " + p[0] + " " + w[1];
                    f.Fu = nail ? 600 : w[1] == "4.6" ? 400 : w[1] == "8.8" ? 800 : w[1] == "S235" ? 360 : w[1] == "S355" ? 490 : double.NaN;
                    if (nail) f.DHead = 2 * d; if (!all.Any(a => a.Id == f.Id)) all.Add(f);
                }
            }
            return all;
        }

        /// <summary>Columns id, type, d, l; optional shank, d_inner, d_head, l_thread, f_u_k, My_Rk_Nmm, f_ax_k, f_head_k, rho_a, f_tens_k_N, source, status. An empty cell or 0: not declared.</summary>
        public static List<Fastener> Read(string path)
        {
            List<Fastener> all = new List<Fastener>();
            foreach (Dictionary<string, string> r in Csv.Read(path))
            {
                Func<string, double> n = k => { double v = Csv.Number(r, k); return v > 0 ? v : double.NaN; }; string id = Csv.Text(r, "id"), type = Csv.Text(r, "type"); if (id.Length == 0) continue; double d = n("d");
                if (double.IsNaN(d)) throw new InvalidDataException("The fastener list: " + id + " has no diameter."); if (!new[] { "Nail", "Screw", "Bolt", "Dowel" }.Contains(type)) throw new InvalidDataException("The fastener list: " + id + " is a \"" + type + "\"; use Nail, Screw, Bolt or Dowel.");
                all.Add(new Fastener { Id = id, Type = type, Shank = Csv.Text(r, "shank"), D = d, L = double.IsNaN(n("l")) ? 0 : n("l"), DInner = n("d_inner"), DHead = n("d_head"), LThread = n("l_thread"), Fu = n("f_u_k"), My = n("My_Rk_Nmm"), Fax = n("f_ax_k"), Fhead = n("f_head_k"), RhoA = n("rho_a"), Ftens = n("f_tens_k_N"), Source = Csv.Text(r, "source"), Status = Csv.Text(r, "status").ToUpperInvariant() });
            }
            return all;
        }
        public static Fastener Find(IEnumerable<Fastener> all, string id) { string s = Plain(id); return all.FirstOrDefault(f => Plain(f.Id) == s); }
        private static string Plain(string s) { return (s ?? "").Replace(" ", "").ToLowerInvariant(); }
    }
}
