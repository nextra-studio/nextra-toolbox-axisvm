using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;

namespace AxisVM_plugin.Core
{
    /// <summary>A timber or board to build something from: N/mm², kg/m³ (mean). NaN where the source has nothing.</summary>
    public sealed class TimberMaterial
    {
        public string Name = "", From = "";
        /// <summary>OSB, plywood, particle board ...: values in the plane of the board.</summary>
        public bool Board;
        /// <summary>The source marks the values as not checked yet.</summary>
        public bool Unverified, Glulam, Lvl;
        /// <summary>ρ_k was not given and is taken as ρ_mean / 1.2, the ratio of EN 338, on the safe side for glulam and LVL.</summary>
        public bool RhoGuessed;
        public double E, G, Rho, E90 = double.NaN, E05 = double.NaN, Fm = double.NaN, Ft = double.NaN, Fc = double.NaN, Fc90 = double.NaN, Fv = double.NaN, RhoK = double.NaN; /// <summary>Boards: planar (rolling) shear.</summary>
        public double Fr = double.NaN;
        public override string ToString() { return Name + (Unverified ? "  (check its values)" : ""); }
    }

    /// <summary>
    /// The materials a user can choose from: those of the open model, AxisVM's own library, and materials.csv on this PC.
    /// AxisVM's library has no OSB or plywood: OSB is built in, plywood comes from the CSV, because its values depend on the product.
    /// </summary>
    public static class TimberMaterials
    {
        public static string File { get { return Path.Combine(JoistTables.Folder, "materials.csv"); } }

        public static List<TimberMaterial> Load(IAxisVMApplication app, IAxisVMModel model)
        {
            List<TimberMaterial> all = new List<TimberMaterial>();
            if (model != null) for (int i = 1; i <= model.Materials.Count; i++) try { Add(all, Of(model.Materials.Item[i], "this model")); } catch { }
            if (app != null)
                try
                {
                    Array names; app.Catalog.GetMaterialNamesByType(ENationalDesignCode.ndcEuroCode, EMaterialType.mtTimber, out names);
                    if (names != null) foreach (object n in names) { AxisVMMaterial m; if (app.Catalog.GetMaterial(ENationalDesignCode.ndcEuroCode, (string)n, out m) > 0 && m != null) Add(all, Of(m, "AxisVM library")); }
                }
                catch { }
            if (System.IO.File.Exists(File)) foreach (TimberMaterial m in Read(File)) Put(all, m); foreach (TimberMaterial m in Boards()) Put(all, m);
            foreach (TimberMaterial m in all) if (double.IsNaN(m.RhoK)) { m.RhoK = m.Rho / 1.2; m.RhoGuessed = true; } return all;
        }

        /// <summary>OSB by EN 12369-1:2001, Table 2: in the plane of the board, along its strong direction; strengths are the lowest of all thicknesses from 6 to 25 mm. ρ_mean is not in the standard.</summary>
        public static List<TimberMaterial> Boards()
        {
            const string from = "EN 12369-1:2001, Table 2"; return new List<TimberMaterial>
            {
                new TimberMaterial { Name = "OSB/3", From = from, Board = true, E = 3800, E90 = 3000, G = 1080, Rho = 600, RhoK = 550, Fm = 14.8, Ft = 9.0, Fc = 14.8, Fc90 = 12.4, Fv = 6.8, Fr = 1.0 },
                new TimberMaterial { Name = "OSB/4", From = from, Board = true, E = 4300, E90 = 3200, G = 1090, Rho = 600, RhoK = 550, Fm = 21.0, Ft = 10.9, Fc = 17.0, Fv = 6.9, Fr = 1.1 }
            };
        }
        private static void Put(List<TimberMaterial> all, TimberMaterial m) { TimberMaterial had = Find(all, m.Name); if (had == null) all.Add(m); else { Fill(had, m); had.Board |= m.Board; } }

        private static void Fill(TimberMaterial m, TimberMaterial o) { Func<double, double, double> f = (a, b) => double.IsNaN(a) ? b : a; m.E05 = f(m.E05, o.E05); m.Fm = f(m.Fm, o.Fm); m.Ft = f(m.Ft, o.Ft); m.Fc = f(m.Fc, o.Fc); m.Fc90 = f(m.Fc90, o.Fc90); m.Fv = f(m.Fv, o.Fv); m.Fr = f(m.Fr, o.Fr); m.RhoK = f(m.RhoK, o.RhoK); }
        private static void Add(List<TimberMaterial> all, TimberMaterial m) { if (m != null && Find(all, m.Name) == null) all.Add(m); }

        private static TimberMaterial Of(IAxisVMMaterial m, string from)
        {
            if (m.MaterialType != EMaterialType.mtTimber || m.ex <= 0 || m.Gmean <= 0) return null;
            if (m.MaterialDesignName == "I-joist") return null;   // the stand-ins of the tool I-joist section
            return new TimberMaterial { Name = m.Name, From = from, E = m.ex / 1e3, G = m.Gmean / 1e3, Rho = m.Rho, E05 = Some(m.E005), Fm = Some(m.fmk), Ft = Some(m.ft0k), Fc = Some(m.fc0k), Fv = Some(Math.Max(m.fvkz, m.fvky)), Fc90 = Some(Math.Max(m.fc90kz, m.fc90ky)), Glulam = m.TimberType == ETimberType.ttGLULAM, Lvl = m.TimberType == ETimberType.ttLVL };
        }
        private static double Some(double kPa) { return kPa > 0 ? kPa / 1e3 : double.NaN; }

        /// <summary>Columns id, family, E0_mean, G_mean, rho_mean; optional E0_05, fm_k, ft0_k, fc0_k, fc90_k, fv_k, fr_k, rho_k, status. Rows without E, G or mass are left out.</summary>
        public static List<TimberMaterial> Read(string path)
        {
            List<TimberMaterial> all = new List<TimberMaterial>();
            foreach (Dictionary<string, string> r in Csv.Read(path))
            {
                Func<string, double> n = k => { double v = Csv.Number(r, k); return v > 0 ? v : double.NaN; }; string status = Csv.Text(r, "status").ToUpperInvariant(), family = Csv.Text(r, "family");
                TimberMaterial m = new TimberMaterial
                {
                    Name = Csv.Text(r, "id"), From = Csv.Text(r, "standard"), Board = family == "Panel", Glulam = family.StartsWith("Glulam", StringComparison.OrdinalIgnoreCase) || Csv.Text(r, "id").StartsWith("GL"), Lvl = family.IndexOf("LVL", StringComparison.OrdinalIgnoreCase) >= 0, Unverified = status.Contains("VERIFY") || status.Contains("TEMPLATE"), E = n("E0_mean"), G = n("G_mean"), Rho = n("rho_mean"),
                    E90 = n("E90_mean"), E05 = n("E0_05"), Fm = n("fm_k"), Ft = n("ft0_k"), Fc = n("fc0_k"), Fc90 = n("fc90_k"), Fv = n("fv_k"), Fr = n("fr_k"), RhoK = n("rho_k")
                };
                if (m.Name.Length > 0 && !double.IsNaN(m.E) && !double.IsNaN(m.G) && !double.IsNaN(m.Rho)) all.Add(m);
            }
            return all;
        }

        /// <summary>"GL24h" is "GL 24h", "Kerto-S" is "KERTO-S".</summary>
        public static TimberMaterial Find(IEnumerable<TimberMaterial> all, string name) { string s = Plain(name); return all.FirstOrDefault(m => Plain(m.Name) == s); }
        private static string Plain(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

        /// <summary>An own I-joist from two materials and its sizes in mm; stiffness and mass follow from them (JoistSectionValues).</summary>
        public static Joist Joist(string name, double bf, double hf, double h, double bw, TimberMaterial flange, TimberMaterial web)
        {
            return new Joist
            {
                Name = name, Family = JoistTables.OwnFamily, Source = "flanges " + flange.Name + ", web " + web.Name, Bf = bf, Hf = hf, H = h, Bw = bw, Weight = double.NaN, FlangeMaterial = flange.Name, WebMaterial = web.Name,
                E = flange.E, Gf = flange.G, RhoF = flange.Rho, E05 = flange.E05, Fm = flange.Fm, Ft = flange.Ft, Fc = flange.Fc, Ew = web.E, Gw = web.G, RhoW = web.Rho, Fwm = web.Fm, Fv = web.Fv, Fvp = web.Fr
            };
        }
    }
}
