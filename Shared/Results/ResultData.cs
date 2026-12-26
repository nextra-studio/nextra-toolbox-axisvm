using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nextra.Results
{
    /// <summary>One load case or combination that has results.</summary>
    public sealed class ResultCase
    {
        public int Id;
        public bool Combination;
        public string Name = "";
        /// <summary>"ULS", "SLS" or "" (load cases and other combinations).</summary>
        public string Group = "";
        public bool Nonlinear;
        /// <summary>Nonlinear: the load level read (the last one) out of <see cref="Levels"/>. 0 for linear results.</summary>
        public int Level, Levels;
        /// <summary>Nonlinear: the share of the load reached at that level, as AxisVM reports it (1 = all of it). NaN when unknown.</summary>
        public double LoadFactor = double.NaN;
        public bool Converged = true;

        public string Title
        {
            get { return Name + (Nonlinear ? " (nonlinear)" : ""); }
        }

        /// <summary>What the user must know before using a nonlinear result; "" when there is nothing.</summary>
        public string Warning
        {
            get
            {
                return Nonlinear ? Of(Name, LoadFactor, Converged) : "";
            }
        }

        /// <summary>The sentence about a nonlinear result that is not the full load or did not converge; "" when it is fine.</summary>
        public static string Of(string name, double factor, bool converged)
        {
            if (!converged) return name + ": the nonlinear analysis did not converge at its last load level.";
            if (!double.IsNaN(factor) && factor < 0.999)
                return name + ": the nonlinear analysis stopped at " + (factor * 100).ToString("0.#", CultureInfo.InvariantCulture) + " % of the load.";
            return "";
        }
    }

    public sealed class ResultComponent
    {
        public readonly string Name, Unit;
        public ResultComponent(string name, string unit) { Name = name; Unit = unit; }
    }

    /// <summary>The element a value belongs to, with its attributes and its geometry in metres.</summary>
    public sealed class ResultElement
    {
        /// <summary>"node", "line", "domain" or "surface" (one finite element of a domain).</summary>
        public string What = "";
        public int Id;
        /// <summary>Surface elements: the domain they belong to.</summary>
        public int Domain;
        public string Type = "", Material = "", Section = "", Support = "";
        /// <summary>m; 0 when it has none.</summary>
        public double Thickness;
        /// <summary>Timber members: the creep factor AxisVM divides the stiffness with (1 + kdef). 0 when it has none.</summary>
        public double Kdef;
        /// <summary>The Rhino objects it stands for; empty for what was drawn in AxisVM. One curve can be several lines, and one line several curves.</summary>
        public List<string> Rhino = new List<string>();
        /// <summary>One point, the points along a line, or the corners of a surface.</summary>
        public List<double[]> Points = new List<double[]>();

        /// <summary>Members: the direction of local z (My bends in the plane of x and z). Null when unknown.</summary>
        public double[] LocalZ;

        public string Title { get { return char.ToUpperInvariant(What[0]) + What.Substring(1) + " " + Id; } }
    }

    public sealed class ResultRow
    {
        public ResultElement Element;
        /// <summary>Where on the element: "x = 1.25 m", "top", "centre".</summary>
        public string At = "";
        public double[] Point;
        /// <summary>One value per component of the kind; NaN when AxisVM gives none.</summary>
        public double[] Values;
    }

    public sealed class ResultTable
    {
        public ResultKind Kind;
        public ResultCase Case;
        public List<ResultRow> Rows = new List<ResultRow>();
        public List<string> Notes = new List<string>();
    }

    /// <summary>
    /// One sort of result. Everything that shows results (the AxisVM window, the results file, Rhino, Grasshopper, the
    /// assistant tools) is made from <see cref="All"/>, so a new sort is one new entry here.
    /// </summary>
    public sealed class ResultKind
    {
        public string Key, Name, Axes;
        public ResultComponent[] Components;

        private static ResultComponent[] Of(params string[] nameUnit)
        {
            ResultComponent[] c = new ResultComponent[nameUnit.Length / 2];
            for (int i = 0; i < c.Length; i++) c[i] = new ResultComponent(nameUnit[2 * i], nameUnit[2 * i + 1]);
            return c;
        }

        private const string Global = "global X, Y, Z", Local = "local axes of the member", SurfaceLocal = "local axes of the domain",
                             Support = "axes of the support (global unless it is turned); the force on the support, so a load down is negative";

        private static ResultComponent[] Forces(string f, string m) { return Of("Nx", f, "Vy", f, "Vz", f, "Tx", m, "My", m, "Mz", m); }
        private static ResultComponent[] Reactions(string f, string m) { return Of("Rx", f, "Ry", f, "Rz", f, "Rxx", m, "Ryy", m, "Rzz", m); }

        public static readonly ResultKind[] All =
        {
            new ResultKind { Key = "displacements", Name = "Displacements of nodes", Axes = Global,
                Components = Of("eX", "mm", "eY", "mm", "eZ", "mm", "fX", "mrad", "fY", "mrad", "fZ", "mrad", "eR", "mm") },
            new ResultKind { Key = "line_displacements", Name = "Displacements along members", Axes = Global,
                Components = Of("eX", "mm", "eY", "mm", "eZ", "mm", "fX", "mrad", "fY", "mrad", "fZ", "mrad", "eR", "mm") },
            new ResultKind { Key = "line_forces", Name = "Member forces", Axes = Local, Components = Forces("kN", "kNm") },
            new ResultKind { Key = "line_stresses", Name = "Member stresses", Axes = Local,
                Components = Of("Smin", "N/mm²", "Smax", "N/mm²", "Vmax", "N/mm²", "von Mises", "N/mm²") },
            new ResultKind { Key = "nodal_reactions", Name = "Reactions of nodal supports", Axes = Support, Components = Reactions("kN", "kNm") },
            new ResultKind { Key = "line_reactions", Name = "Reactions of line supports", Axes = Support, Components = Reactions("kN/m", "kNm/m") },
            new ResultKind { Key = "surface_reactions", Name = "Reactions of surface supports", Axes = SurfaceLocal,
                Components = Of("Rx", "kN/m²", "Ry", "kN/m²", "Rz", "kN/m²") },
            new ResultKind { Key = "edge_hinges", Name = "Edge hinge forces", Axes = "local axes of the edge", Components = Forces("kN/m", "kNm/m") },
            new ResultKind { Key = "springs", Name = "Spring forces", Axes = "local axes of the spring", Components = Reactions("kN", "kNm") },
            new ResultKind { Key = "gaps", Name = "Gap forces", Axes = Local, Components = Of("Nx", "kN") },
            new ResultKind { Key = "links", Name = "Link element forces", Axes = "local axes of the link",
                Components = Forces("kN (line links: kN/m)", "kNm (line links: kNm/m)") },
            new ResultKind { Key = "surface_forces", Name = "Surface forces", Axes = SurfaceLocal,
                Components = Of("nx", "kN/m", "ny", "kN/m", "nxy", "kN/m", "mx", "kNm/m", "my", "kNm/m", "mxy", "kNm/m", "vxz", "kN/m", "vyz", "kN/m") },
            new ResultKind { Key = "surface_stresses", Name = "Surface stresses", Axes = SurfaceLocal,
                Components = Of("Sxx", "N/mm²", "Syy", "N/mm²", "Sxy", "N/mm²", "Sxz", "N/mm²", "Syz", "N/mm²", "von Mises", "N/mm²", "S1", "N/mm²", "S2", "N/mm²") },
            new ResultKind { Key = "surface_strains", Name = "Surface strains (calculated)", Axes = SurfaceLocal,
                Components = Of("εxx", "‰", "εyy", "‰", "γxy", "‰", "ε1", "‰", "ε2", "‰") },
        };

        public static ResultKind Find(string key)
        {
            return All.FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Where results come from: the open AxisVM model, or a results file.</summary>
    public interface IResultSource
    {
        /// <summary>The model's name, and when the results were read.</summary>
        string Title { get; }
        List<ResultCase> Cases { get; }
        /// <summary>The sorts of result it may have.</summary>
        List<ResultKind> Kinds { get; }
        /// <summary>Members and domains, to show the values on.</summary>
        List<ResultElement> Model { get; }
        /// <summary>The sections and materials of the model with all their values.</summary>
        List<PropertySet> Properties { get; }
        ResultTable Table(ResultKind kind, ResultCase c);
    }

    public static class ResultMath
    {
        /// <summary>
        /// For every element and place the smallest and the largest value of one component over the given tables, with the
        /// case it comes from. Kept from the single cases, so the governing one is always known.
        /// </summary>
        public static List<KeyValuePair<ResultRow, ResultCase>> Envelope(IEnumerable<ResultTable> tables, int component, bool largest)
        {
            Dictionary<string, KeyValuePair<ResultRow, ResultCase>> best = new Dictionary<string, KeyValuePair<ResultRow, ResultCase>>();
            List<string> order = new List<string>();
            foreach (ResultTable t in tables)
            {
                Dictionary<string, int> seen = new Dictionary<string, int>();   // two sections can have the same x: the two sides of a jump
                foreach (ResultRow r in t.Rows)
                {
                    string key = r.Element.What + r.Element.Id + "|" + r.At; int n;
                    seen.TryGetValue(key, out n); seen[key] = n + 1; key += "|" + n;
                    double v = r.Values[component];
                    if (double.IsNaN(v)) continue;
                    KeyValuePair<ResultRow, ResultCase> old;
                    if (!best.TryGetValue(key, out old)) order.Add(key);
                    else if (largest ? v <= old.Key.Values[component] : v >= old.Key.Values[component]) continue;
                    best[key] = new KeyValuePair<ResultRow, ResultCase>(r, t.Case);
                }
            }
            return order.Select(k => best[k]).ToList();
        }
    }
}
