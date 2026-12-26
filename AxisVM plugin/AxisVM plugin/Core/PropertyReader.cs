using System;
using System.Collections.Generic;
using AxisVM;
using Nextra.Results;

namespace AxisVM_plugin.Core
{
    /// <summary>Every section and material of the model with the values AxisVM calculates with. AxisVM works in kN and m; here N/mm², mm.</summary>
    public static class PropertyReader
    {
        /// <summary>Why a section or material could not be read; empty when all could.</summary>
        public static readonly List<string> Problems = new List<string>();

        public static List<PropertySet> Read(IAxisVMModel model)
        {
            Problems.Clear(); List<PropertySet> all = new List<PropertySet>();
            int n = Count(() => model.CrossSections.Count);
            for (int i = 1; i <= n; i++) try { all.Add(Section(model.CrossSections.Item[i])); } catch (Exception ex) { Problems.Add("Section " + i + ": " + ex.Message); }
            n = Count(() => model.Materials.Count);
            for (int i = 1; i <= n; i++) try { all.Add(Material(model.Materials.Item[i])); } catch (Exception ex) { Problems.Add("Material " + i + ": " + ex.Message); }
            return all;
        }
        private static int Count(Func<int> f) { try { return f(); } catch (Exception ex) { Problems.Add(ex.Message); return 0; } }

        private sealed class Reader
        {
            public readonly PropertySet Set; public Reader(PropertySet s) { Set = s; }
            /// <summary>Adds the value; leaves it out when AxisVM has none, and, when zero means "does not apply", when it is zero.</summary>
            public void Add(string key, string name, string unit, double factor, Func<double> read, bool zeroToo)
            {
                double v; try { v = read(); } catch { return; }
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1e30 || (v == 0 && !zeroToo)) return;
                Set.Items.Add(new PropertyValue(key, name, unit, v * factor));
            }
            public void Text(string key, string name, Func<string> read) { try { string s = read(); if (!string.IsNullOrEmpty(s)) Set.Items.Add(new PropertyValue(key, name, s)); } catch { } }
        }

        public static PropertySet Section(IAxisVMCrossSection c)
        {
            Reader r = new Reader(new PropertySet { What = ModelProperties.Section, Name = (c.Name ?? "").Trim() });
            const string mm = "mm", mm2 = "mm²", mm3 = "mm³", mm4 = "mm⁴";
            r.Text("shape", "Shape", () => c.CrossSectionShape.ToString().Substring(3));
            r.Add("h", "Depth", mm, 1e3, () => c.h, false); r.Add("b", "Width", mm, 1e3, () => c.b, false); r.Add("tw", "Web thickness", mm, 1e3, () => c.tw, false); r.Add("tf", "Flange thickness", mm, 1e3, () => c.tf, false);
            r.Add("A", "Area", mm2, 1e6, () => c.aX, true); r.Add("Ay", "Shear area along y", mm2, 1e6, () => c.aY, true); r.Add("Az", "Shear area along z", mm2, 1e6, () => c.aZ, true);
            r.Add("It", "Torsional moment of inertia", mm4, 1e12, () => c.Ix, true); r.Add("Iy", "Moment of inertia about y", mm4, 1e12, () => c.Iy, true); r.Add("Iz", "Moment of inertia about z", mm4, 1e12, () => c.Iz, true);
            r.Add("Iyz", "Product of inertia", mm4, 1e12, () => Math.Abs(c.Iyz) < 1e-9 * c.Iy ? 0 : c.Iyz, false); r.Add("I1", "Moment of inertia, principal axis 1", mm4, 1e12, () => c.I1, false); r.Add("I2", "Moment of inertia, principal axis 2", mm4, 1e12, () => c.I2, false);
            r.Add("Iw", "Warping constant", "mm⁶", 1e18, () => c.Iw, false);
            r.Add("W1t", "Elastic modulus, axis 1, top", mm3, 1e9, () => c.W1t, true); r.Add("W1b", "Elastic modulus, axis 1, bottom", mm3, 1e9, () => c.W1b, true); r.Add("W2t", "Elastic modulus, axis 2, top", mm3, 1e9, () => c.W2t, true); r.Add("W2b", "Elastic modulus, axis 2, bottom", mm3, 1e9, () => c.W2b, true);
            r.Add("W1pl", "Plastic modulus, axis 1", mm3, 1e9, () => c.W1pl, false); r.Add("W2pl", "Plastic modulus, axis 2", mm3, 1e9, () => c.W2pl, false);
            r.Add("iy", "Radius of gyration about y", mm, 1e3, () => Math.Sqrt(c.Iy / c.aX), false); r.Add("iz", "Radius of gyration about z", mm, 1e3, () => Math.Sqrt(c.Iz / c.aX), false);
            r.Add("yG", "Centre of gravity, y", mm, 1e3, () => c.Yg, false); r.Add("zG", "Centre of gravity, z", mm, 1e3, () => c.Zg, false); r.Add("yS", "Shear centre, y", mm, 1e3, () => c.Ys, false); r.Add("zS", "Shear centre, z", mm, 1e3, () => c.Zs, false);
            r.Add("U", "Perimeter", mm, 1e3, () => c.OuterPerimeter, false);
            return r.Set;
        }

        public static PropertySet Material(IAxisVMMaterial m)
        {
            Reader r = new Reader(new PropertySet { What = ModelProperties.Material, Name = (m.Name ?? "").Trim() });
            const string f = "N/mm²"; EMaterialType type = EMaterialType.mtOther; try { type = m.MaterialType; } catch { }
            r.Text("type", "Material type", () => type.ToString().Substring(2)); r.Text("code", "Design code", () => m.NationalDesignName); r.Text("class", "Class", () => m.MaterialDesignName);
            r.Add("E", "Modulus of elasticity along the member", f, 1e-3, () => m.ex, true); r.Add("Ey", "Modulus of elasticity, y", f, 1e-3, () => m.ey, false); r.Add("Ez", "Modulus of elasticity, z", f, 1e-3, () => m.ez, false);
            r.Add("G", "Shear modulus", f, 1e-3, () => type == EMaterialType.mtTimber && m.Gmean > 0 ? m.Gmean : m.ex / 2 / (1 + m.Nux), true);
            r.Add("nu", "Poisson's ratio", "", 1, () => m.Nux, true); r.Add("alpha", "Thermal expansion", "1/K", 1, () => m.Alfax, true); r.Add("rho", "Density", "kg/m³", 1, () => m.Rho, true);
            if (type == EMaterialType.mtSteel || type == EMaterialType.mtAluminium)
            {
                r.Add("fy", "Yield strength", f, 1e-3, () => m.Fy, false); r.Add("fu", "Ultimate strength", f, 1e-3, () => m.Fu, false);
                r.Add("fy40", "Yield strength, thick", f, 1e-3, () => m.Fy40, false); r.Add("fu40", "Ultimate strength, thick", f, 1e-3, () => m.Fu40, false);
            }
            else if (type == EMaterialType.mtConcrete)
            {
                r.Add("fck", "Compressive strength", f, 1e-3, () => m.Fck, false); r.Add("gammaC", "Partial factor", "", 1, () => m.GammaC, false); r.Add("alphacc", "Factor αcc", "", 1, () => m.Alfacc, false); r.Add("phi", "Creep coefficient", "", 1, () => m.Fit, false);
            }
            else if (type == EMaterialType.mtTimber)
            {
                r.Text("timber", "Timber type", () => m.TimberType.ToString().Substring(2)); r.Add("E005", "Modulus of elasticity, 5 %", f, 1e-3, () => m.E005, false);
                r.Add("fmk", "Bending strength", f, 1e-3, () => m.fmk, false); r.Add("ft0k", "Tension along the grain", f, 1e-3, () => m.ft0k, false); r.Add("ft90k", "Tension across the grain", f, 1e-3, () => m.ft90k, false);
                r.Add("fc0k", "Compression along the grain", f, 1e-3, () => m.fc0k, false); r.Add("fc90k", "Compression across the grain", f, 1e-3, () => m.fc90kz > 0 ? m.fc90kz : m.fc90ky, false); r.Add("fc90ky", "Compression across the grain, y", f, 1e-3, () => m.fc90ky, false);
                r.Add("fvk", "Shear strength, z", f, 1e-3, () => m.fvkz, false); r.Add("fvky", "Shear strength, y", f, 1e-3, () => m.fvky, false); r.Add("frk", "Rolling shear strength", f, 1e-3, () => m.frk, false);
                r.Add("gammaM", "Partial factor", "", 1, () => m.GammaM, false); r.Add("kcr", "Crack factor", "", 1, () => m.kcr, false);
            }
            return r.Set;
        }
    }
}
