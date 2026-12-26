using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>One I-joist: what its approval declares. mm, N/mm², kN, kNm, kNm². NaN where the table has nothing.</summary>
    public sealed class Joist
    {
        public string Name = "", Family = "", Source = "", FlangeMaterial = "", WebMaterial = "";
        public double Bf, Hf, H, Bw, Weight, AF = double.NaN, AW = double.NaN;
        /// <summary>Flange (LVL) and web (OSB) material.</summary>
        public double E, E05 = double.NaN, Fm = double.NaN, Ft = double.NaN, Fc = double.NaN, Fwm = double.NaN, Fv = double.NaN, Fvp = double.NaN, Ew = double.NaN, Gw = double.NaN;
        /// <summary>Only for an own joist: G of the flange, mean densities of flange and web.</summary>
        public double Gf = double.NaN, RhoF = double.NaN, RhoW = double.NaN;
        public double Mk = double.NaN, EI = double.NaN, Vk = double.NaN, GA = double.NaN, GIt = double.NaN, Mtk = double.NaN;
        /// <summary>Per flange: weak-axis bending, shear across, compression, axial stiffness, weak-axis moment.</summary>
        public double EIzFlange = double.NaN, GAyFlange = double.NaN, NckFlange = double.NaN, EAFlange = double.NaN, MzkFlange = double.NaN;
        /// <summary>Bearing resistance by support length, without and with web stiffeners: length mm, kN, kN.</summary>
        public readonly List<double[]> End = new List<double[]>(), Inner = new List<double[]>();
        public override string ToString() { return Name; }
    }

    /// <summary>A stiffness for AxisVM, and whether the approval gives it or it was calculated from what it gives.</summary>
    public sealed class JoistValue { public string Key = "", Name = "", Unit = "", From = ""; public double Value; public bool Declared; }

    /// <summary>
    /// The rectangle AxisVM gets for an I-joist. Flange and web have different stiffness, so no real rectangle has the right EA, EI, GA and GIt
    /// at once: the outline is flange width x depth, and A, Iy, Iz, It and the shear areas are set by themselves to the wanted stiffness / E or G.
    /// </summary>
    public sealed class JoistSectionValues
    {
        /// <summary>N/mm². Any G gives the same GA and GIt, because the areas are made with it; this one is that of LVL flatwise.</summary>
        public const double G = 600;
        public Joist Joist; public readonly List<JoistValue> Values = new List<JoistValue>();
        public double this[string key] { get { return Values.First(v => v.Key == key).Value; } }

        public double A { get { return this["EA"] * 1e3 / Joist.E; } }
        public double Iy { get { return this["EIy"] * 1e9 / Joist.E; } }
        public double Iz { get { return this["EIz"] * 1e9 / Joist.E; } }
        public double Az { get { return this["GAz"] * 1e3 / G; } }
        public double Ay { get { return this["GAy"] * 1e3 / G; } }
        public double It { get { return this["GIt"] * 1e9 / G; } }
        /// <summary>kg/m³, so that density x A is the declared mass per metre.</summary>
        public double Density { get { return Mass / A * 1e6; } }
        /// <summary>kg/m: declared, or flanges and web by their densities.</summary>
        public double Mass { get { Joist j = Joist; return j.Weight > 0 ? j.Weight : (2 * j.Bf * j.Hf * j.RhoF + j.Bw * (j.H - 2 * j.Hf) * j.RhoW) / 1e6; } }

        public static JoistSectionValues Of(Joist j)
        {
            JoistSectionValues v = new JoistSectionValues { Joist = j }; double af = double.IsNaN(j.AF) ? j.Bf * j.Hf : j.AF, gf = double.IsNaN(j.Gf) ? G : j.Gf, e = (j.H - j.Hf) / 2, hw = j.H - 2 * j.Hf;
            v.Add("EIy", "Bending, strong axis", "kNm²", j.EI, (j.E * 2 * (j.Bf * j.Hf * j.Hf * j.Hf / 12 + j.Bf * j.Hf * e * e) + j.Ew * j.Bw * hw * hw * hw / 12) / 1e9, "", "E I of the flanges and of the web between them");
            v.Add("GAz", "Shear, strong axis", "kN", j.GA, j.Gw * j.Bw * j.H / 1e3, "", "G of the web x web thickness x depth");
            v.Add("EA", "Axial", "kN", 2 * j.EAFlange, 2 * j.E * af / 1e3, "2 flanges; the web is left out", "2 x E x flange area; the web is left out");
            v.Add("EIz", "Bending, weak axis", "kNm²", 2 * j.EIzFlange, 2 * j.E * j.Hf * j.Bf * j.Bf * j.Bf / 12 / 1e9, "2 flanges", "2 x E x h b³ / 12 of a flange");
            v.Add("GAy", "Shear, weak axis", "kN", 2 * j.GAyFlange, 2 * gf * af / 1e3, "2 flanges", "2 x G x flange area (" + gf.ToString("0") + " N/mm²)");
            v.Add("GIt", "Torsion", "kNm²", j.GIt, 2 * gf * Torsion(j.Bf, j.Hf) / 1e9, "", "2 flanges as rectangles, G " + gf.ToString("0") + " N/mm²");
            if (double.IsNaN(v.Mass) || v.Mass <= 0) throw new ArgumentException("Mass: neither the mass per metre nor the densities of flange and web are known.");
            return v;
        }
        private void Add(string key, string name, string unit, double declared, double calculated, string how, string otherwise)
        {
            bool given = !double.IsNaN(declared) && declared > 0; double x = given ? declared : calculated;
            if (double.IsNaN(x) || x <= 0) throw new ArgumentException(name + ": the table of " + Joist.Name + " gives neither this stiffness nor what is needed to calculate it.");
            Values.Add(new JoistValue { Key = key, Name = name, Unit = unit, Value = x, Declared = given, From = given ? "declared" + (how.Length > 0 ? ", " + how : "") : "calculated: " + otherwise });
        }
        /// <summary>St. Venant torsion constant of a rectangle, within 0.5 %.</summary>
        internal static double Torsion(double b, double h) { double a = Math.Max(b, h), t = Math.Min(b, h); return a * t * t * t * (1.0 / 3 - 0.21 * t / a * (1 - Math.Pow(t / a, 4) / 12)); }
    }

    /// <summary>The joists: those the toolbox brings (Finnjoist and Finnstud, ETA-02/0026), or joists.csv on this PC in their place, and the own ones.</summary>
    public static class JoistTables
    {
        public static string Folder { get { return Environment.GetEnvironmentVariable("NEXTRA_TOOLBOX_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NextraToolbox", "data"); } }
        public static string File { get { return Path.Combine(Folder, "joists.csv"); } }

        /// <summary>The joists of the table on this PC, else those of the toolbox; and the own ones. Throws with a sentence for the user when it cannot be read.</summary>
        public static List<Joist> Load() { List<Joist> all = System.IO.File.Exists(File) ? Read(File) : BuiltIn(); if (System.IO.File.Exists(OwnFile)) all.AddRange(Read(OwnFile)); return all; }

        /// <summary>The table inside the toolbox.</summary>
        public static List<Joist> BuiltIn() { using (Stream s = typeof(JoistTables).Assembly.GetManifestResourceStream("joists-fji.csv")) using (StreamReader r = new StreamReader(s)) return Rows(Csv.Parse(r.ReadToEnd())); }

        public const string OwnFamily = "Own";
        /// <summary>The joists the user built. AxisVM keeps only the stand-in rectangle, so flange, web and materials are remembered here.</summary>
        public static string OwnFile { get { return Path.Combine(Folder, "joists-own.csv"); } }

        private static string Values(Joist j) { return string.Join("|", new[] { j.Bf, j.Hf, j.H, j.Bw, j.Weight, j.E, j.E05, j.Fm, j.Ft, j.Fc, j.Fwm, j.Fv, j.Fvp, j.Ew, j.Gw, j.EI, j.GA, j.EIzFlange, j.EAFlange, j.Gf, j.RhoF, j.RhoW }.Select(v => double.IsNaN(v) ? "" : v.ToString("G10", CultureInfo.InvariantCulture))) + "|" + j.FlangeMaterial + "|" + j.WebMaterial; }

        /// <summary>The name an own joist can have: its own, or with -2, -3 ... when another joist has it already. Members of older models are found by that name.</summary>
        public static string FreeName(Joist joist)
        {
            List<Joist> all = Load(); string name = joist.Name, v = Values(joist); for (int n = 2; all.Any(j => Plain(j.Name) == Plain(name) && (j.Family != OwnFamily || Values(j) != v)); n++) name = joist.Name + "-" + n; return name;
        }

        /// <summary>Keeps an own joist; one of the same name is replaced.</summary>
        public static void Save(Joist joist)
        {
            List<Joist> own = System.IO.File.Exists(OwnFile) ? Read(OwnFile) : new List<Joist>(); own.RemoveAll(j => Plain(j.Name) == Plain(joist.Name)); own.Add(joist); Directory.CreateDirectory(Folder);
            Func<double, string> n = v => double.IsNaN(v) ? "" : v.ToString("R", CultureInfo.InvariantCulture); Func<string, string> t = s => "\"" + s.Replace("\"", "\"\"") + "\"";
            List<string> rows = new List<string> { "name,family,b_f_mm,h_f_mm,h_mm,b_w_mm,weight_kg_m,E_mean_MPa,E_05_MPa,f_m_MPa,f_t_MPa,f_c_MPa,f_wm_MPa,f_v_MPa,f_vp_MPa,E_w_MPa,G_w_MPa,EI_kNm2,GA_kN,EIz_f_kNm2,EA_f_kN,G_f_MPa,rho_f,rho_w,flange_material,web_material,source" };
            rows.AddRange(own.Select(j => string.Join(",", new[] { t(j.Name), t(OwnFamily) }.Concat(new[] { j.Bf, j.Hf, j.H, j.Bw, j.Weight, j.E, j.E05, j.Fm, j.Ft, j.Fc, j.Fwm, j.Fv, j.Fvp, j.Ew, j.Gw, j.EI, j.GA, j.EIzFlange, j.EAFlange, j.Gf, j.RhoF, j.RhoW }.Select(n)).Concat(new[] { t(j.FlangeMaterial), t(j.WebMaterial), t(j.Source) }))));
            string temp = OwnFile + ".new"; System.IO.File.WriteAllLines(temp, rows); if (System.IO.File.Exists(OwnFile)) System.IO.File.Replace(temp, OwnFile, null); else System.IO.File.Move(temp, OwnFile);
        }

        public static List<Joist> Read(string path) { return Rows(Csv.Read(path)); }
        private static List<Joist> Rows(List<Dictionary<string, string>> rows)
        {
            List<Joist> all = new List<Joist>();
            foreach (string need in new[] { "name", "b_f_mm", "h_f_mm", "h_mm", "b_w_mm", "weight_kg_m", "E_mean_MPa", "EI_kNm2" })
                if (rows.Count > 0 && !rows[0].ContainsKey(need)) throw new InvalidDataException("The joist table has no column \"" + need + "\".");
            foreach (Dictionary<string, string> r in rows)
            {
                Func<string, double> n = k => Csv.Number(r, k); string name = r["name"].Trim(); if (name.Length == 0) continue;
                Joist j = new Joist
                {
                    Name = name, Family = Csv.Text(r, "family"), Source = Csv.Text(r, "source"), FlangeMaterial = Csv.Text(r, "flange_material"), WebMaterial = Csv.Text(r, "web_material"), Gf = n("G_f_MPa"), RhoF = n("rho_f"), RhoW = n("rho_w"), Bf = n("b_f_mm"), Hf = n("h_f_mm"), H = n("h_mm"), Bw = n("b_w_mm"), Weight = n("weight_kg_m"), AF = n("A_F_mm2"), AW = n("A_W_mm2"),
                    E = n("E_mean_MPa"), E05 = n("E_05_MPa"), Fm = n("f_m_MPa"), Ft = n("f_t_MPa"), Fc = n("f_c_MPa"), Fwm = n("f_wm_MPa"), Fv = n("f_v_MPa"), Fvp = n("f_vp_MPa"), Ew = n("E_w_MPa"), Gw = n("G_w_MPa"),
                    Mk = n("M_k_kNm"), EI = n("EI_kNm2"), Vk = n("V_k_kN"), GA = n("GA_kN"), GIt = n("GIt_kNm2"), Mtk = n("Mt_k_kNm"), EIzFlange = n("EIz_f_kNm2"), GAyFlange = n("GAQ_f_kN"), NckFlange = n("N_ck_f_kN"), EAFlange = n("EA_f_kN"), MzkFlange = n("Mz_k_f_kNm")
                };
                bool built = !double.IsNaN(j.Ew) && !double.IsNaN(j.RhoF) && !double.IsNaN(j.RhoW);   // then mass and EI follow from the parts
                foreach (double v in new[] { j.Bf, j.Hf, j.H, j.Bw, built ? 1 : j.Weight, j.E, built ? 1 : j.EI }) if (double.IsNaN(v) || v <= 0) throw new InvalidDataException("The joist table: " + name + " has an empty or wrong size, mass, E or EI.");
                foreach (string k in r.Keys.Where(k => k.StartsWith("R_") && !k.EndsWith("_s")))
                {
                    string[] p = k.Split('_'); double length; if (p.Length != 3 || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out length) || double.IsNaN(n(k))) continue;
                    (p[1] == "end" ? j.End : j.Inner).Add(new[] { length, n(k), n(k + "_s") });
                }
                j.End.Sort((a, b) => a[0].CompareTo(b[0])); j.Inner.Sort((a, b) => a[0].CompareTo(b[0])); all.Add(j);
            }
            return all;
        }

        /// <summary>The joist a section of the model stands for, by its name; null when it is none of the table.</summary>
        public static Joist Find(IEnumerable<Joist> all, string section) { string s = Plain(section); return all.FirstOrDefault(j => Plain(j.Name) == s || Plain(JoistNames.Of(j)) == s); }
        /// <summary>A name without the " (2)" that a second section of that name gets.</summary>
        internal static string Base(string s) { return System.Text.RegularExpressions.Regex.Replace(s ?? "", @" \(\d+\)$", ""); }
        private static string Plain(string s) { return Base(s).Replace(" ", "").ToLowerInvariant(); }
    }

    /// <summary>
    /// Names that say what a joist is: FJI58x300-39_LVL_OSB, I58x300-39-10_KertoS_OSB3 = flange width x depth - flange thickness - web thickness _ flange _ web.
    /// AxisVM keeps only a stand-in rectangle, so the name is what a later tool, or another PC, can read.
    /// </summary>
    public static class JoistNames
    {
        private static readonly System.Text.RegularExpressions.Regex Form = new System.Text.RegularExpressions.Regex(@"^(?<p>[A-Za-z]*)(?<b>\d+(\.\d+)?)x(?<h>\d+(\.\d+)?)(-(?<hf>\d+(\.\d+)?))?(-(?<bw>\d+(\.\d+)?))?(_(?<f>[^_]+)_(?<w>[^_]+))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        internal static string Plain(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()); }
        private static string N(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

        /// <summary>The name of section and material in AxisVM.</summary>
        public static string Of(Joist j) { return j.Family == JoistTables.OwnFamily || Plain(j.FlangeMaterial).Length == 0 || Plain(j.WebMaterial).Length == 0 ? j.Name : j.Name.Replace(" ", "") + "_" + Plain(j.FlangeMaterial) + "_" + Plain(j.WebMaterial); }

        /// <summary>The name proposed for an own joist.</summary>
        public static string Own(double bf, double hf, double h, double bw, string flange, string web) { return "I" + N(bf) + "x" + N(h) + "-" + N(hf) + "-" + N(bw) + "_" + Plain(flange) + "_" + Plain(web); }

        /// <summary>What a section name says; false when it does not have this form. Sizes that are not in it are NaN, materials "".</summary>
        public static bool Read(string name, out double bf, out double hf, out double h, out double bw, out string flange, out string web)
        {
            System.Text.RegularExpressions.Match m = Form.Match(JoistTables.Base(name).Replace(" ", "")); Func<string, double> n = g => m.Groups[g].Success ? double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : double.NaN;
            bf = h = hf = bw = double.NaN; flange = web = ""; if (!m.Success) return false; bf = n("b"); h = n("h"); hf = n("hf"); bw = n("bw"); flange = m.Groups["f"].Value; web = m.Groups["w"].Value; return bf > 0 && h > 0;
        }
    }

    /// <summary>A small reader for the tables of the toolbox: a header line, comma or semicolon, quotes, "." as decimal sign, lines with # are remarks.</summary>
    public static class Csv
    {
        public static List<Dictionary<string, string>> Read(string path)
        {
            string text; using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (StreamReader r = new StreamReader(f)) text = r.ReadToEnd(); return Parse(text);
        }
        public static List<Dictionary<string, string>> Parse(string text)
        {
            List<Dictionary<string, string>> rows = new List<Dictionary<string, string>>(); string[] head = null; char by = ',';
            foreach (string line in text.Split('\n').Select(l => l.TrimEnd('\r')))
            {
                if (line.Trim().Length == 0 || line.StartsWith("#")) continue;
                if (head == null) { by = line.Count(x => x == ';') > line.Count(x => x == ',') ? ';' : ','; head = Cells(line, by).Select(h => h.Trim()).ToArray(); continue; }
                List<string> c = Cells(line, by); Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < head.Length; i++) d[head[i]] = i < c.Count ? c[i].Trim() : ""; rows.Add(d);
            }
            return rows;
        }
        private static List<string> Cells(string line, char by)
        {
            List<string> cells = new List<string>(); System.Text.StringBuilder now = new System.Text.StringBuilder(); bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { now.Append('"'); i++; } else quoted = !quoted; }
                else if (c == by && !quoted) { cells.Add(now.ToString()); now.Length = 0; } else now.Append(c);
            }
            cells.Add(now.ToString()); return cells;
        }
        public static string Text(Dictionary<string, string> r, string key) { string s; return r.TryGetValue(key, out s) ? s : ""; }
        public static double Number(Dictionary<string, string> r, string key) { double v; return double.TryParse(Text(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
    }
}
