using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>One section of the model and the joist it stands for.</summary>
    public sealed class JoistMatch
    {
        public const double Close = 0.005, Off = 0.02;
        public string Section = "", How = ""; public Joist Joist; /// <summary>mm and kNm²: outline and E Iy of the section in the model.</summary>
        public double Width, Depth, EI; /// <summary>Joists to offer first.</summary>
        public List<Joist> Offer = new List<Joist>();

        /// <summary>"" or a sentence when the model calculates with another stiffness than the joist has.</summary>
        public string Differs
        {
            get
            {
                if (Joist == null || !(EI > 0)) return ""; double ei = JoistSectionValues.Of(Joist)["EIy"], off = EI / ei - 1; if (Math.Abs(off) <= Off) return "";
                return Section + " has EI " + EI.ToString("0") + " kNm² in the model, and " + Joist.Name + " has " + ei.ToString("0") + ". Forces of continuous joists follow the model: give the members this joist with the tool I-joist section.";
            }
        }

        /// <param name="chosen">the name of the joist that was chosen for this section before; null: none</param>
        public static JoistMatch Find(string section, double width, double depth, double ei, List<Joist> table, List<TimberMaterial> wood, string chosen)
        {
            JoistMatch m = new JoistMatch { Section = section, Width = width, Depth = depth, EI = ei }; double bf, hf, h, bw; string flange, web; bool form = JoistNames.Read(section, out bf, out hf, out h, out bw, out flange, out web);
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < 0.06; Func<Joist, double> stiff = j => { try { return JoistSectionValues.Of(j)["EIy"]; } catch (ArgumentException) { return double.NaN; } };
            List<Joist> sized = table.Where(j => form ? near(j.Bf, bf) && near(j.H, h) && (double.IsNaN(hf) || near(j.Hf, hf)) && (double.IsNaN(bw) || near(j.Bw, bw)) : near(j.Bf, width) && near(j.H, depth)).ToList(), alike = sized.Where(j => ei > 0 && Math.Abs(stiff(j) / ei - 1) <= Close).ToList();
            m.Offer = sized.Concat(table.Where(j => near(j.H, form ? h : depth)).OrderBy(j => Math.Abs(j.Bf - (form ? bf : width)))).Distinct().Take(14).ToList();
            if (chosen != null) { m.Joist = JoistTables.Find(table, chosen); if (m.Joist != null) return m.Say("your choice"); }
            if ((m.Joist = JoistTables.Find(table, section)) != null) return m.Say("by its name");
            if (form && flange.Length > 0)
            {
                TimberMaterial f = TimberMaterials.Find(wood, flange), w = TimberMaterials.Find(wood, web); Joist like = sized.Count > 0 && sized.All(j => near(j.Hf, sized[0].Hf) && near(j.Bw, sized[0].Bw)) ? sized[0] : null; double t = double.IsNaN(hf) && like != null ? like.Hf : hf, s = double.IsNaN(bw) && like != null ? like.Bw : bw;
                if (f != null && w != null && t > 0 && s > 0 && h > 2 * t) { m.Joist = TimberMaterials.Joist(JoistTables.Base(section), bf, t, h, s, f, w); m.Offer.Insert(0, m.Joist); return m.Say("from the sizes and materials in its name"); }
            }
            if (form && flange.Length > 0) { m.How = "not known"; return m; }   // it names materials that are not known here: another joist of this size would be a guess
            if (form && sized.Count == 1) { m.Joist = sized[0]; return m.Say("by the sizes in its name"); }
            if (alike.Count == 1) { m.Joist = alike[0]; return m.Say("by its size and stiffness"); }
            m.How = "not known"; return m;
        }
        private JoistMatch Say(string how) { How = how; if (!Offer.Contains(Joist)) Offer.Insert(0, Joist); return this; }
    }

    /// <summary>Which joist was chosen by hand for a section, by model. Kept on this PC beside the joist tables.</summary>
    public static class JoistChoices
    {
        public static string File { get { return Path.Combine(JoistTables.Folder, "joists-chosen.csv"); } }
        private static List<string[]> All() { return System.IO.File.Exists(File) ? Csv.Read(File).Select(r => new[] { Csv.Text(r, "model"), Csv.Text(r, "section"), Csv.Text(r, "joist") }).ToList() : new List<string[]>(); }
        private static bool Same(string[] r, string model, string section) { return string.Equals(r[0], model, StringComparison.OrdinalIgnoreCase) && r[1] == section; }

        /// <summary>null: nothing was chosen.</summary>
        public static string Get(string model, string section) { if (string.IsNullOrEmpty(model)) return null; try { return All().Where(r => Same(r, model, section)).Select(r => r[2]).LastOrDefault(); } catch (IOException) { return null; } }

        /// <param name="joist">null: forget the choice</param>
        public static void Set(string model, string section, string joist)
        {
            if (string.IsNullOrEmpty(model)) return; List<string[]> all = All(); all.RemoveAll(r => Same(r, model, section)); if (joist != null) all.Add(new[] { model, section, joist }); Directory.CreateDirectory(JoistTables.Folder);
            System.IO.File.WriteAllLines(File, new[] { "model,section,joist" }.Concat(all.Skip(Math.Max(0, all.Count - 2000)).Select(r => string.Join(",", r.Select(x => "\"" + x.Replace("\"", "\"\"") + "\"")))));
        }
    }
}
