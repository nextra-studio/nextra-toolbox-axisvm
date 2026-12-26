using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>"I-joist section": a section and a material with the EA, EI, GA and GIt of an FJI or another I-joist.</summary>
    public static class JoistSectionFunction
    {
        private const string Title = "I-joist section";
        public const string ShearCreep = "AxisVM has one creep factor per member and uses that of bending. Shear creeps more (kdef 1.5 and 2.25 for a web of OSB), so AxisVM's final deflection of short, deep joists is a little low. The tool I-joist check takes both.";

        internal sealed class Assigned { public int Section, Material, Changed; public readonly List<string> Notes = new List<string>(); }

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("JoistSection");
            try
            {
                IAxisVMModel model = app.Models.Item[1]; if (model == null) return -1;
                List<int> ids = SectionModifierFunction.SelectedLines(model); List<Joist> table; string problem = "";
                try { table = JoistTables.Load(); } catch (Exception ex) { table = new List<Joist>(); problem = ex.Message; }
                using (JoistSectionForm f = new JoistSectionForm(table, problem, ids.Count, TimberMaterials.Load(app, model)))
                {
                    f.ModelPath = PathOf(model); if (f.ShowDialog() != System.Windows.Forms.DialogResult.OK) return 1;
                    Assigned r = Run(model, f.Joist, f.Assign ? ids : new List<int>(), f.ServiceClass, f.Ribs);
                    List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(f.Joist.Name, "section and material") };
                    if (f.Assign) facts.Add(new KeyValuePair<string, string>(r.Changed.ToString(), "lines have it"));
                    using (ResultForm done = new ResultForm(icon, Title, f.Joist.Name + (f.Assign ? " given to " + Kit.Count(r.Changed, "line", "lines") + "." : " is in the lists of sections and materials."), f.Assign && r.Changed < ids.Count ? Tone.Warn : Tone.Good, facts, r.Notes)) done.ShowDialog();
                }
            }
            catch (Exception ex) { Kit.Say(null, icon, Title, "I-joist section stopped", ex.Message, Tone.Bad); return 0; }
            return 1;
        }

        internal static string PathOf(IAxisVMModel m) { try { return m.FileName ?? ""; } catch { return ""; } }

        /// <summary>Makes the section and the material, or finds the ones made before, and gives them to the lines. No windows.</summary>
        internal static Assigned Run(IAxisVMModel model, Joist joist, List<int> lines, int serviceClass, bool ribs)
        {
            string renamed = null; if (joist.Family == JoistTables.OwnFamily) try { string free = JoistTables.FreeName(joist); if (free != joist.Name) { renamed = "You have another joist named " + joist.Name + ", so this one is " + free + "."; joist.Name = free; } } catch { }
            JoistSectionValues v = JoistSectionValues.Of(joist); Assigned r = new Assigned(); if (renamed != null) r.Notes.Add(renamed);
            ModelScene.UndoStep(model, Title); model.BeginUpdate();
            try
            {
                r.Material = Material(model, v, serviceClass); r.Section = Section(model, v);
                foreach (int id in lines)
                {
                    string why = LineSection.Change(model, id, delegate { return r.Section; }, r.Material, serviceClass, Kdef(serviceClass), ribs);
                    if (why == null) r.Changed++; else r.Notes.Add("Line " + id + ": " + why + ".");
                }
            }
            finally { model.EndUpdate(); try { model.Refresh(); } catch { } }
            r.Notes.Add("Flange and web together are one rectangle " + joist.Bf.ToString("0.#") + " x " + joist.H.ToString("0.#") + " mm with the stiffness of the I-joist. The timber design of AxisVM checks bending and shear with strengths set to match this joist" + (double.IsNaN(joist.Vk) && double.IsNaN(joist.Fv) ? "; no shear strength is known, so it will show far too much use in shear" : "") + ". Do not rely on its lateral buckling check: it takes a solid rectangle. It has no bearing check either. The tool I-joist check has the full design.");
            if (joist.Family == JoistTables.OwnFamily) try { JoistTables.Save(joist); } catch (Exception ex) { r.Notes.Add("The joist could not be kept for the tool I-joist check: " + ex.Message); }
            if (lines.Count > 0) { if (!ribs) r.Notes.Add("These beams have no shear deformation in AxisVM. Tick \"with shear deformation\" to count it."); r.Notes.Add(ShearCreep); }
            return r;
        }

        /// <summary>For bending: Table 2-3 of ETA-02/0026, the same as LVL in EN 1995-1-1 Table 3.2.</summary>
        public static double Kdef(int serviceClass) { return serviceClass == 1 ? 0.6 : 0.8; }

        /// <summary>Only the section and the material; the caller holds the undo step.</summary>
        internal static Assigned Make(IAxisVMModel model, Joist joist, int serviceClass) { JoistSectionValues v = JoistSectionValues.Of(joist); Assigned r = new Assigned(); r.Material = Material(model, v, serviceClass); r.Section = Section(model, v); return r; }

        private static string FreeName(string name, Func<string, int> find, Func<int, bool> same, out int found)
        {
            string free = name; for (int n = 2; ; n++) { found = find(free); if (found <= 0 || same(found)) return free; free = name + " (" + n + ")"; }
        }
        private static bool Near(double a, double b) { return Math.Abs(a - b) <= 1e-4 * Math.Max(Math.Abs(a), Math.Abs(b)); }

        private static string Kept(string what, double got, double want) { return Near(got, want) ? "" : " " + what + " is " + got.ToString("G5") + " instead of " + want.ToString("G5") + ";"; }

        private static int Material(IAxisVMModel model, JoistSectionValues v, int serviceClass)
        {
            Joist j = v.Joist; double E = j.E * 1e3, G = JoistSectionValues.G * 1e3, fm = JoistDesign.RectangleBending(j) * 1e3, fv = JoistDesign.RectangleShear(j, serviceClass) * 1e3; int id;
            Func<int, bool> same = delegate(int i) { IAxisVMMaterial x = model.Materials.Item[i]; return Near(x.ex, E) && Near(x.Rho, v.Density) && Near(x.Gmean, G) && Near(x.fvkz, fv) && (double.IsNaN(fm) || Near(x.fmk, fm)); };
            id = model.Materials.IndexOf(j.Name); if (id > 0 && same(id)) return id;   // made before the names told the materials
            string name = FreeName(JoistNames.Of(j), delegate(string n) { return model.Materials.IndexOf(n); }, same, out id);
            if (id > 0) return id;
            id = model.Materials.AddTimber(ENationalDesignCode.ndcEuroCode, "Eurocode", "I-joist", name, 0x7FB5D8, 0x305070, E, E / 30, E / 30, 0.2, 0.2, 0.2, 5e-6, 5e-6, 5e-6, v.Density);
            if (id <= 0) throw new InvalidOperationException("AxisVM could not add the material " + name + " (error " + id + ").");
            IAxisVMMaterial m = model.Materials.Item[id]; m.TimberType = ETimberType.ttLVL; m.Gmean = G;
            if (!double.IsNaN(j.E05)) m.E005 = j.E05 * 1e3; if (!double.IsNaN(fm)) m.fmk = fm; m.fvkz = fv; m.kcr = 1; m.GammaM = 1.2; if (!double.IsNaN(j.Ft)) m.ft0k = j.Ft * 1e3; if (!double.IsNaN(j.Fc)) m.fc0k = j.Fc * 1e3;
            m = model.Materials.Item[id]; if (!Near(m.Gmean, G) || !Near(m.ex, E) || !Near(m.fvkz, fv)) throw new InvalidOperationException("AxisVM did not keep E, G and f_v of the material " + name + ".");
            return id;
        }

        private static int Section(IAxisVMModel model, JoistSectionValues v)
        {
            Joist j = v.Joist; double a = v.A / 1e6, iy = v.Iy / 1e12, iz = v.Iz / 1e12, az = v.Az / 1e6; int id;
            Func<int, bool> same = delegate(int i) { IAxisVMCrossSection x = model.CrossSections.Item[i]; return Near(x.aX, a) && Near(x.Iy, iy) && Near(x.Iz, iz) && Near(x.aZ, az) && Near(x.aY, v.Ay / 1e6) && Near(x.Ix, v.It / 1e12); };
            id = model.CrossSections.IndexOf(j.Name); if (id > 0 && same(id)) return id;
            string name = FreeName(JoistNames.Of(j), delegate(string n) { return model.CrossSections.IndexOf(n); }, same, out id);
            if (id > 0) return id;
            id = model.CrossSections.AddRectangular(name, j.Bf / 1e3, j.H / 1e3, ECrossSectionProcess.cspOther); if (id <= 0) throw new InvalidOperationException("AxisVM could not add the section " + name + " (error " + id + ").");
            IAxisVMCrossSection c = model.CrossSections.Item[id]; double hz = j.H / 2e3, hy = j.Bf / 2e3;
            c.aX = a; c.Ix = v.It / 1e12; c.Iy = iy; c.Iz = iz;
            // so that N/A + M/W is the stress in the flange
            c.W1t = c.W1b = c.W1pl = iy / hz; c.W2t = c.W2b = c.W2pl = iz / hy;
            // never write Iw: AxisVM ignores it and sets both shear areas back to 5/6 A at the next reading (measured, X8, December 2026)
            c.aY = v.Ay / 1e6; c.aZ = az;
            c = model.CrossSections.Item[id];
            string lost = Kept("A", c.aX, a) + Kept("Iy", c.Iy, iy) + Kept("Iz", c.Iz, iz) + Kept("Az", c.aZ, az) + Kept("Ay", c.aY, v.Ay / 1e6) + Kept("Ix", c.Ix, v.It / 1e12);
            if (lost.Length > 0) throw new InvalidOperationException("AxisVM did not keep the values of the section " + name + ", do not use it:" + lost);
            return id;
        }
    }
}
