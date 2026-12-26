using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Nextra.Results
{
    /// <summary>One property of a section, a material or a member: a number with its unit, or a text.</summary>
    public sealed class PropertyValue
    {
        /// <summary>Short and plain, so it can be typed: "EIy", "fmk".</summary>
        public string Key = "";
        public string Name = "", Unit = "", Text = "";
        public double Value = double.NaN;

        public PropertyValue(string key, string name, string unit, double value) { Key = key; Name = name; Unit = unit; Value = value; }
        public PropertyValue(string key, string name, string text) { Key = key; Name = name; Text = text ?? ""; }
        public bool IsText { get { return double.IsNaN(Value); } }
        public string Plain { get { return IsText ? Text : ModelProperties.Number(Value); } }
        public override string ToString() { return Key + " = " + Plain + (Unit.Length > 0 ? " " + Unit : ""); }
    }

    /// <summary>All properties of one section or one material of the model, as AxisVM has them.</summary>
    public sealed class PropertySet
    {
        /// <summary>"section" or "material".</summary>
        public string What = "";
        public string Name = "";
        public List<PropertyValue> Items = new List<PropertyValue>();
        public PropertyValue this[string key] { get { return Items.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase)); } }
        public double Get(string key) { PropertyValue v = this[key]; return v == null ? double.NaN : v.Value; }
    }

    /// <summary>What a member or a surface has: its section, its material and the stiffness of the two together.</summary>
    public static class ModelProperties
    {
        public const string Section = "section", Material = "material";

        public static PropertySet Find(IEnumerable<PropertySet> all, string what, string name)
        {
            return all.FirstOrDefault(p => p.What == what && string.Equals(p.Name, name, StringComparison.Ordinal)) ??
                   all.FirstOrDefault(p => p.What == what && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The sections of a member: one, or the first and the last of a tapered one ("A to B").</summary>
        public static List<PropertySet> SectionsOf(ResultElement e, IEnumerable<PropertySet> all)
        {
            List<PropertySet> list = all.ToList(), hit = new List<PropertySet>();
            PropertySet one = Find(list, Section, e.Section); if (one != null) { hit.Add(one); return hit; }
            for (int at = e.Section.IndexOf(" to ", StringComparison.Ordinal); at > 0; at = e.Section.IndexOf(" to ", at + 1, StringComparison.Ordinal))
            {
                PropertySet a = Find(list, Section, e.Section.Substring(0, at)), b = Find(list, Section, e.Section.Substring(at + 4));
                if (a != null && b != null) { hit.Add(a); hit.Add(b); return hit; }
            }
            return hit;
        }

        /// <summary>
        /// The stiffness of a member: E of the material along the grain times the section values, G likewise. Without creep:
        /// AxisVM itself divides by 1 + kdef for timber, which is given apart. A tapered member has the values of its start, and those of its end as "EIy_end".
        /// </summary>
        public static List<PropertyValue> Stiffness(ResultElement e, IEnumerable<PropertySet> all)
        {
            List<PropertyValue> v = new List<PropertyValue>(); List<PropertySet> list = all.ToList();
            PropertySet m = Find(list, Material, e.Material); if (m == null) return v;
            double E = m.Get("E"), G = m.Get("G"), rho = m.Get("rho");
            Action<string, string, string, double> add = (key, name, unit, x) => { if (!double.IsNaN(x) && !double.IsInfinity(x)) v.Add(new PropertyValue(key, name, unit, x)); };
            if (e.What == "line")
            {
                List<PropertySet> of = SectionsOf(e, list);
                for (int i = 0; i < of.Count; i++)
                {
                    PropertySet s = of[i]; string end = i == 0 ? "" : "_end", at = of.Count == 1 ? "" : i == 0 ? ", at the start" : ", at the end";
                    add = (key, name, unit, x) => { if (!double.IsNaN(x) && !double.IsInfinity(x)) v.Add(new PropertyValue(key + end, name + at, unit, x)); };
                    // N/mm² x mm² = N; N/mm² x mm⁴ = Nmm²
                    add("EA", "Axial stiffness", "kN", E * s.Get("A") / 1e3);
                    add("EIy", "Bending stiffness about y", "kNm²", E * s.Get("Iy") / 1e9); add("EIz", "Bending stiffness about z", "kNm²", E * s.Get("Iz") / 1e9);
                    add("GAy", "Shear stiffness along y", "kN", G * s.Get("Ay") / 1e3); add("GAz", "Shear stiffness along z", "kN", G * s.Get("Az") / 1e3);
                    add("GIt", "Torsional stiffness", "kNm²", G * s.Get("It") / 1e9); add("mass", "Mass per length", "kg/m", rho * s.Get("A") / 1e6);
                }
            }
            else if (e.Thickness > 0)
            {
                double t = e.Thickness * 1000, nu = m.Get("nu"), Ey = m.Get("Ey");
                add("thickness", "Thickness", "mm", t); add("mass", "Mass per area", "kg/m²", rho * e.Thickness);
                add("Et", "Membrane stiffness, E t", "kN/m", E * t);
                if (!double.IsNaN(nu) && Math.Abs(E - Ey) <= 1e-6 * E) add("D", "Plate bending stiffness, E t³ / 12 (1 - ν²)", "kNm²/m", E * t * t * t / 12 / (1 - nu * nu) / 1e6);
            }
            if (e.Kdef > 0) add("kdef", "Creep factor AxisVM uses for displacements", "", e.Kdef);
            return v;
        }

        public static string Number(double v)
        {
            if (double.IsNaN(v)) return ""; double a = Math.Abs(v);
            if (a > 0 && (a < 1e-3 || a >= 1e9)) return v.ToString("0.#####E+0", CultureInfo.InvariantCulture);
            return (a >= 1000 ? Math.Round(v, 2) : v).ToString("G7", CultureInfo.InvariantCulture).Contains("E") ? v.ToString("0.##", CultureInfo.InvariantCulture) : v.ToString("G7", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>What to put on the Rhino objects.</summary>
    public sealed class AttributeChoice
    {
        /// <summary>Null: all there are.</summary>
        public List<ResultKind> Kinds; public List<ResultCase> Cases;
        /// <summary>Only these components ("My", "eZ"); null: all.</summary>
        public HashSet<string> Components;
        /// <summary>The largest and the smallest over the cases, with where they come from.</summary>
        public bool Extremes = true;
        /// <summary>The largest and the smallest of every case by itself.</summary>
        public bool EachCase;
        public bool Properties = true;
    }

    /// <summary>
    /// Results and properties as attribute text for the Rhino objects:
    /// "AxRes_Force_My_max_kNm" = "45.2", "AxRes_Force_My_max_from" = "ULS 3, x = 2.5 m", "AxProp_EIy_kNm2" = "17548".
    /// The value is a bare number and the unit stands in the name, so Grasshopper and text fields can calculate with it. The names do not
    /// begin with Ax_: the live link, the export and AxPickup only look at Ax_ and so never take a result for something to build.
    /// </summary>
    public static class ResultAttributes
    {
        public const string Results = "AxRes_", Properties = "AxProp_";

        public static bool IsMine(string key)
        {
            return key != null && (key.StartsWith(Results, StringComparison.OrdinalIgnoreCase) || key.StartsWith(Properties, StringComparison.OrdinalIgnoreCase));
        }

        private static readonly Dictionary<string, string> Short = new Dictionary<string, string>
        {
            { "displacements", "Node" }, { "line_displacements", "Disp" }, { "line_forces", "Force" }, { "line_stresses", "Stress" }, { "nodal_reactions", "Reaction" },
            { "line_reactions", "LineReaction" }, { "surface_reactions", "SurfReaction" }, { "edge_hinges", "Hinge" }, { "springs", "Spring" }, { "gaps", "Gap" },
            { "links", "Link" }, { "surface_forces", "SurfForce" }, { "surface_stresses", "SurfStress" }, { "surface_strains", "SurfStrain" }
        };

        private const string Fancy = "²³⁴⁶εγνρα", Simple = "2346egnra";
        /// <summary>Letters everybody can type.</summary>
        public static string Ascii(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s.Replace("‰", "permil").Replace(" ", "")) { int i = Fancy.IndexOf(c); b.Append(i < 0 ? c : Simple[i]); }
            return b.ToString();
        }

        /// <summary>"AxRes_Force_My_max", without the unit.</summary>
        public static string Name(ResultKind kind, int component, bool largest)
        {
            string s; if (!Short.TryGetValue(kind.Key, out s)) s = kind.Key;
            return Results + s + "_" + Ascii(kind.Components[component].Name) + (largest ? "_max" : "_min");
        }

        private static string UnitOf(ResultKind kind, int component, ResultElement e)
        {
            string u = kind.Components[component].Unit; int at = u.IndexOf(" (line links: ", StringComparison.Ordinal);
            if (at >= 0) u = e.What == "line" ? u.Substring(at + 14).TrimEnd(')') : u.Substring(0, at);
            return Ascii(u);
        }

        /// <summary>The object a Rhino id stands for: one face of a polysurface is "[id]_f2".</summary>
        public static string ObjectOf(string id) { int face = id.LastIndexOf("_f", StringComparison.Ordinal); return (face > 0 ? id.Substring(0, face) : id).ToLowerInvariant(); }

        private sealed class Best { public double Max = double.MinValue, Min = double.MaxValue; public ResultRow MaxRow, MinRow; public ResultCase MaxCase, MinCase; }

        /// <summary>
        /// The attributes of every Rhino object that has any, by object id. One curve can be several members and one member several curves:
        /// the object gets the largest and the smallest of all it stands for. wanted: null for all objects.
        /// </summary>
        public static Dictionary<string, List<KeyValuePair<string, string>>> Build(IResultSource source, AttributeChoice choice, HashSet<string> wanted, string written)
        {
            Dictionary<string, List<KeyValuePair<string, string>>> all = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
            Func<string, List<KeyValuePair<string, string>>> of = id => { List<KeyValuePair<string, string>> l; if (!all.TryGetValue(id, out l)) all[id] = l = new List<KeyValuePair<string, string>>(); return l; };
            Func<ResultElement, List<string>> objects = e => e.Rhino.Select(ObjectOf).Where(id => wanted == null || wanted.Contains(id)).Distinct().ToList();

            if (choice.Properties) AddProperties(source, objects, of);
            List<ResultKind> kinds = choice.Kinds ?? source.Kinds; List<ResultCase> cases = choice.Cases ?? source.Cases;
            HashSet<string> withResults = new HashSet<string>();
            foreach (ResultKind kind in kinds)
            {
                int n = kind.Components.Length; Dictionary<string, Best[]> total = new Dictionary<string, Best[]>(); List<KeyValuePair<ResultCase, Dictionary<string, Best[]>>> each = new List<KeyValuePair<ResultCase, Dictionary<string, Best[]>>>();
                foreach (ResultCase c in cases)
                {
                    Dictionary<string, Best[]> one = new Dictionary<string, Best[]>();
                    Dictionary<ResultElement, List<string>> known = new Dictionary<ResultElement, List<string>>();
                    foreach (ResultRow r in source.Table(kind, c).Rows)
                    {
                        List<string> ids; if (!known.TryGetValue(r.Element, out ids)) known[r.Element] = ids = objects(r.Element);
                        foreach (string id in ids) { if (choice.Extremes) Take(total, id, n, r, c); if (choice.EachCase) Take(one, id, n, r, c); }
                    }
                    if (choice.EachCase) each.Add(new KeyValuePair<ResultCase, Dictionary<string, Best[]>>(c, one));
                }
                for (int i = 0; i < n; i++)
                {
                    if (choice.Components != null && !choice.Components.Contains(kind.Components[i].Name) && !choice.Components.Contains(Ascii(kind.Components[i].Name))) continue;
                    foreach (KeyValuePair<string, Best[]> kv in total) { Put(of(kv.Key), kind, i, kv.Value[i], "", true); withResults.Add(kv.Key); }
                    foreach (KeyValuePair<ResultCase, Dictionary<string, Best[]>> c in each) foreach (KeyValuePair<string, Best[]> kv in c.Value) { Put(of(kv.Key), kind, i, kv.Value[i], " [" + c.Key.Title + "]", false); withResults.Add(kv.Key); }
                }
            }
            foreach (KeyValuePair<string, List<KeyValuePair<string, string>>> kv in all.Where(x => x.Value.Count > 0))
                kv.Value.Insert(0, P((withResults.Contains(kv.Key) ? Results : Properties) + "Source", written));
            return all.Where(x => x.Value.Count > 0).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        }

        private static KeyValuePair<string, string> P(string k, string v) { return new KeyValuePair<string, string>(k, v); }

        private static void Take(Dictionary<string, Best[]> into, string id, int n, ResultRow r, ResultCase c)
        {
            Best[] b; if (!into.TryGetValue(id, out b)) { b = new Best[n]; for (int i = 0; i < n; i++) b[i] = new Best(); into[id] = b; }
            for (int i = 0; i < n; i++)
            {
                double v = r.Values[i]; if (double.IsNaN(v)) continue;
                if (v > b[i].Max) { b[i].Max = v; b[i].MaxRow = r; b[i].MaxCase = c; }
                if (v < b[i].Min) { b[i].Min = v; b[i].MinRow = r; b[i].MinCase = c; }
            }
        }

        private static void Put(List<KeyValuePair<string, string>> to, ResultKind kind, int i, Best b, string tail, bool from)
        {
            if (b.MaxRow == null) return;
            foreach (bool largest in new[] { true, false })
            {
                ResultRow r = largest ? b.MaxRow : b.MinRow; ResultCase c = largest ? b.MaxCase : b.MinCase; string name = Name(kind, i, largest);
                double v = largest ? b.Max : b.Min; if (Math.Abs(v) < 1e-6) v = 0;   // rounding noise of the solver
                to.Add(P(name + "_" + UnitOf(kind, i, r.Element) + tail, ModelProperties.Number(v)));
                if (from) to.Add(P(name + "_from", c.Title + (r.At.Length > 0 ? ", " + r.At : "")));
            }
        }

        private static void AddProperties(IResultSource source, Func<ResultElement, List<string>> objects, Func<string, List<KeyValuePair<string, string>>> of)
        {
            Dictionary<string, List<PropertyValue>> made = new Dictionary<string, List<PropertyValue>>(); HashSet<string> done = new HashSet<string>(); Dictionary<string, HashSet<string>> like = new Dictionary<string, HashSet<string>>();
            foreach (ResultElement e in source.Model.Where(x => x.What == "line" || x.What == "domain"))
            {
                if (e.Rhino.Count == 0 || e.Material.Length == 0) continue;
                string key = e.What + "|" + e.Section + "|" + e.Material + "|" + e.Thickness + "|" + e.Kdef; List<PropertyValue> v;
                if (!made.TryGetValue(key, out v)) made[key] = v = Of(e, source.Properties);
                foreach (string id in objects(e))
                {
                    IEnumerable<KeyValuePair<string, string>> mine = v.Select(p => P(Properties + p.Key + (p.Unit.Length > 0 ? "_" + Ascii(p.Unit) : ""), p.Plain));
                    if (done.Add(id)) { of(id).AddRange(mine); like[id] = new HashSet<string> { key }; } else if (like[id].Add(key)) Merge(of(id), mine);
                }
            }
        }

        /// <summary>An object that is several members with other properties shows every value, "17551 | 8356", and does not pretend to be one.</summary>
        private static void Merge(List<KeyValuePair<string, string>> has, IEnumerable<KeyValuePair<string, string>> more)
        {
            foreach (KeyValuePair<string, string> now in more)
            {
                int at = has.FindIndex(k => k.Key == now.Key); if (now.Value.Length == 0) continue; if (at < 0) { has.Add(now); continue; }
                if (!has[at].Value.Split(new[] { " | " }, StringSplitOptions.None).Contains(now.Value)) has[at] = P(now.Key, has[at].Value + " | " + now.Value);
            }
        }

        /// <summary>Everything known of one member or surface: names, stiffness, then section and material values ("sec_" and "mat_").</summary>
        public static List<PropertyValue> Of(ResultElement e, IEnumerable<PropertySet> all)
        {
            List<PropertySet> list = all.ToList(); List<PropertyValue> v = new List<PropertyValue> { new PropertyValue("Type", "Type", e.Type) };
            if (e.Section.Length > 0) v.Add(new PropertyValue("Section", "Section", e.Section)); v.Add(new PropertyValue("Material", "Material", e.Material));
            v.AddRange(ModelProperties.Stiffness(e, list));
            if (e.What == "line") { List<PropertySet> s = ModelProperties.SectionsOf(e, list); for (int i = 0; i < s.Count; i++) { string before = i == 0 ? "sec_" : "secEnd_"; v.AddRange(s[i].Items.Select(p => With(before, p))); } }
            PropertySet m = ModelProperties.Find(list, ModelProperties.Material, e.Material); if (m != null) v.AddRange(m.Items.Select(p => With("mat_", p)));
            return v;
        }
        private static PropertyValue With(string before, PropertyValue p) { return new PropertyValue(before + p.Key, p.Name, p.Unit, p.Value) { Text = p.Text }; }
    }
}
