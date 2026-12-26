using System;

namespace AxisVM_plugin.Core
{
    /// <summary>A board on one side of a joist and what holds it: mm, N/mm², kg/m³ (mean), stiffness along the joist.</summary>
    public sealed class DeckLayer
    {
        public bool On; public string Material = ""; public double E = 3000, Rho = 600, T = 18;
        /// <summary>Width that works with one joist; NaN: the joist spacing, at most the joist and the part shear lag leaves.</summary>
        public double Width = double.NaN;
        /// <summary>From the list ("Screw 4.5x60"), or empty with an own K_ser in N/mm.</summary>
        public string FastenerId = "", FastenerType = "Screw"; public double D = 4.5, Kser = double.NaN, Spacing = 200; public bool Predrilled; public int Rows = 1;
        /// <summary>Glued over the whole length: no slip.</summary>
        public bool Glued;
        public DeckLayer Copy() { return (DeckLayer)MemberwiseClone(); }

        /// <summary>K_ser of one fastener into a joist of this density, N/mm.</summary>
        public double SlipOf(double rhoJoist) { return FastenerId.Length == 0 ? Kser : new Fastener { Type = FastenerType, D = D }.Kser(Rho, rhoJoist > 0 ? rhoJoist : 420); }
    }

    /// <summary>Boards that make the joists of the SLS check stiffer. Off by default.</summary>
    public sealed class DeckSettings
    {
        public DeckLayer Top = new DeckLayer { On = true }, Bottom = new DeckLayer { T = 12, D = 3.9 }; public bool On, Floor = true, Roof;
        /// <summary>Use the smaller gain after creep of boards and fasteners for the deflections. The vibration always uses the stiffness at once.</summary>
        public bool AfterCreep;
        public bool For(string group) { return On && (Top.On || Bottom.On) && (group == "Roof" ? Roof : Floor); }
        public DeckSettings Copy() { return new DeckSettings { Top = Top.Copy(), Bottom = Bottom.Copy(), On = On, Floor = Floor, Roof = Roof, AfterCreep = AfterCreep }; }
    }

    /// <summary>The joist the boards are fixed to: mm, mm², mm⁴, N/mm². Length and spacing in m.</summary>
    public sealed class DeckJoist
    {
        public string Name = ""; public double E, A, I, B, H, Rho = 420, Kdef = 0.6, Length, Spacing = 0.6; public int ServiceClass = 1; public bool Continuous, Cantilever;
        /// <summary>B.5.2(1): 0.8 of the span of a continuous member, twice the length of a cantilever.</summary>
        public double Working { get { return Length * (Cantilever ? 2 : Continuous ? 0.8 : 1); } }
    }

    public sealed class DeckResult
    {
        /// <summary>N mm². Rigid: as if glued.</summary>
        public double Joist, Together, Rigid; public double GammaTop = double.NaN, GammaBottom = double.NaN, WidthTop, WidthBottom, KTop, KBottom;
        public double Ratio { get { return Together / Joist; } }
        /// <summary>The same with E / (1 + k_def) and K_ser / (1 + 2 √(k_def k_def)), both compared after creep.</summary>
        public double RatioAfterCreep;
    }

    /// <summary>
    /// Joist with a board above, below or on both sides, held by nails or screws: EN 1995-1-1:2025 B.5, (B.84) to (B.90), for bending deflection. The part of the board that works follows (8.130), shear lag.
    /// The joints between the boards have to pass on their force (glued, or nailed on battens); the annex assumes boards over the full length.
    /// </summary>
    public static class PanelDeck
    {
        /// <summary>Shear lag, (8.130): plywood 0.1 l, OSB 0.15 l, particle board 0.2 l; other boards like plywood.</summary>
        public static double Lag(string material) { int k = Creep.KindOf(material); return k == 1 || k == 2 ? 0.15 : k == 4 ? 0.2 : 0.1; }

        /// <summary>
        /// The frequency of a whole model when its joists get stiffer. Lower than that of the joist on its own: the supports give way too, and only the joist's share of the
        /// flexibility goes down. Higher: other parts help to carry, and only the joist's share of the stiffness goes up. Equal: the root of the gain.
        /// </summary>
        public static double Frequency(double model, double joist, double gain)
        {
            if (!(joist > 0) || !(model > 0) || !(gain > 1)) return model; double a = model * model, b = joist * joist; return a <= b ? Math.Sqrt(1 / (1 / a - (1 - 1 / gain) / b)) : Math.Sqrt(a + b * (gain - 1));
        }

        public static DeckResult Of(DeckSettings s, DeckJoist j)
        {
            if (!(j.E > 0 && j.A > 0 && j.I > 0 && j.H > 0 && j.Length > 0)) throw new ArgumentException("The joist has no size or stiffness.");
            DeckResult r = new DeckResult { Joist = j.E * j.I }; r.Together = Stiffness(s, j, false, false, r); r.Rigid = Stiffness(s, j, false, true, null);
            r.RatioAfterCreep = Stiffness(s, j, true, false, null) / (r.Joist / (1 + j.Kdef)); return r;
        }

        private static double Stiffness(DeckSettings s, DeckJoist j, bool creep, bool rigid, DeckResult tell)
        {
            double L = j.Working * 1000, soft = creep ? 1 + j.Kdef : 1, EA2 = j.E / soft * j.A, own = j.E / soft * j.I, EA1 = 0, EA3 = 0, h1 = 0, h3 = 0;
            for (int side = 0; side < 2; side++)
            {
                DeckLayer d = side == 0 ? s.Top : s.Bottom; if (!d.On) continue; string where = side == 0 ? "The board above" : "The board below"; if (!(d.E > 0 && d.T > 0)) throw new ArgumentException(where + " needs a thickness and an E.");
                double k = d.SlipOf(j.Rho), b = double.IsNaN(d.Width) ? Math.Min(j.Spacing * 1000, j.B + Lag(d.Material) * L) : d.Width; if (!d.Glued && !(k > 0 && d.Spacing > 0 && d.Rows > 0)) throw new ArgumentException(where + " needs fasteners: K and a distance above 0."); if (!(b > 0)) throw new ArgumentException(where + " needs a width above 0.");
                double kd = Creep.Of(Creep.KindOf(d.Material.Length == 0 ? "OSB" : d.Material), Math.Max(1, Math.Min(3, j.ServiceClass))); if (creep && double.IsNaN(kd)) throw new ArgumentException(where + ": this board is not allowed in service class " + j.ServiceClass + ".");
                double e = creep ? d.E / (1 + kd) : d.E, slip = creep ? k / (1 + 2 * Math.Sqrt(kd * j.Kdef)) : k, area = b * d.T, gamma = rigid || d.Glued ? 1 : 1 / (1 + Math.PI * Math.PI * e * area * d.Spacing / d.Rows / (slip * L * L));   // (B.85)
                own += e * area * d.T * d.T / 12; if (side == 0) { EA1 = gamma * e * area; h1 = d.T; } else { EA3 = gamma * e * area; h3 = d.T; }
                if (tell != null) { if (side == 0) { tell.GammaTop = gamma; tell.WidthTop = b; tell.KTop = d.Glued ? double.NaN : k; } else { tell.GammaBottom = gamma; tell.WidthBottom = b; tell.KBottom = d.Glued ? double.NaN : k; } }
            }
            double a2 = (EA1 * (h1 + j.H) - EA3 * (j.H + h3)) / (2 * (EA1 + EA2 + EA3)), a1 = (h1 + j.H) / 2 - a2, a3 = (j.H + h3) / 2 + a2;   // (B.86) to (B.88)
            return own + EA2 * a2 * a2 + EA1 * a1 * a1 + EA3 * a3 * a3;   // (B.84)
        }
    }
}
