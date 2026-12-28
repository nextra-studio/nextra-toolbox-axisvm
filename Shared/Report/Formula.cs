// A formula written once, such as "w_inst = 5*q*L^4/(384*E*I)", and everything a report needs of it: its value, the picture in MathML and the LaTeX, with symbols or with numbers.
// Names: a letter or word, then _ and the index ("f_m.k" prints as f with m,k below). Greek by name: rho, zeta, gamma. Functions: sqrt, min, max, ln, exp, sin, cos, abs. C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Nextra.Report
{
    internal sealed class Formula
    {
        private sealed class Node { public char Kind; public string Text = ""; public double Number; public List<Node> On = new List<Node>(); }   // n number, v name, f function, - minus, and + * / ^

        private readonly Node left, right; private readonly string source;
        public string Source { get { return source; } }

        public Formula(string text)
        {
            source = text; int eq = text.IndexOf('='); if (eq < 0) throw new ArgumentException("No = in the formula " + text); left = new Reader(text.Substring(0, eq)).All(); right = new Reader(text.Substring(eq + 1)).All();
        }

        public double Value(IDictionary<string, double> v) { return Eval(right, v); }
        public IEnumerable<string> Names { get { return Walk(right).Where(n => n.Kind == 'v' && n.Text != "pi").Select(n => n.Text).Distinct(); } }
        private static IEnumerable<Node> Walk(Node n) { yield return n; foreach (Node o in n.On) foreach (Node x in Walk(o)) yield return x; }

        // ------------------------------------------------------------------ reading

        private sealed class Reader
        {
            private readonly string s; private int i;
            public Reader(string s) { this.s = s; }
            public Node All() { Node n = Sum(); Skip(); if (i < s.Length) throw new ArgumentException("Not understood at \"" + s.Substring(i) + "\" in " + s); return n; }
            private void Skip() { while (i < s.Length && s[i] == ' ') i++; }
            private bool Take(char c) { Skip(); if (i < s.Length && s[i] == c) { i++; return true; } return false; }
            private static Node Two(char k, Node a, Node b) { Node n = new Node { Kind = k }; n.On.Add(a); n.On.Add(b); return n; }
            private Node Sum() { Node a = Product(); for (; ; ) { if (Take('+')) a = Two('+', a, Product()); else if (Take('-')) a = Two('-', a, Product()); else return a; } }
            private Node Product() { Node a = Sign(); for (; ; ) { if (Take('*')) a = Two('*', a, Sign()); else if (Take('/')) a = Two('/', a, Sign()); else return a; } }
            private Node Sign() { if (Take('-')) { Node n = new Node { Kind = 'm' }; n.On.Add(Sign()); return n; } return Power(); }
            private Node Power() { Node a = Atom(); return Take('^') ? Two('^', a, Sign()) : a; }
            private Node Atom()
            {
                Skip(); if (i >= s.Length) throw new ArgumentException("The formula ends too early: " + s); if (Take('(')) { Node n = Sum(); if (!Take(')')) throw new ArgumentException("A ) is missing in " + s); return n; }
                int from = i; if (char.IsDigit(s[i])) { while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; string t = s.Substring(from, i - from); return new Node { Kind = 'n', Text = t, Number = double.Parse(t, CultureInfo.InvariantCulture) }; }
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '.' || s[i] == '\'')) i++; if (i == from) throw new ArgumentException("Not understood at \"" + s.Substring(i) + "\" in " + s); Node v = new Node { Kind = 'v', Text = s.Substring(from, i - from) };
                if (Take('(')) { v.Kind = 'f'; do v.On.Add(Sum()); while (Take(',')); if (!Take(')')) throw new ArgumentException("A ) is missing in " + s); } return v;
            }
        }

        private static double Eval(Node n, IDictionary<string, double> v)
        {
            Func<int, double> x = k => Eval(n.On[k], v);
            switch (n.Kind)
            {
                case 'n': return n.Number; case 'm': return -x(0); case '+': return x(0) + x(1); case '-': return x(0) - x(1); case '*': return x(0) * x(1); case '/': return x(0) / x(1); case '^': return Math.Pow(x(0), x(1));
                case 'v': double d; if (n.Text == "pi") return Math.PI; if (!v.TryGetValue(n.Text, out d)) throw new ArgumentException("No value for " + n.Text); return d;
            }
            switch (n.Text) { case "sqrt": return Math.Sqrt(x(0)); case "min": return n.On.Min(o => Eval(o, v)); case "max": return n.On.Max(o => Eval(o, v)); case "ln": return Math.Log(x(0)); case "exp": return Math.Exp(x(0)); case "sin": return Math.Sin(x(0)); case "cos": return Math.Cos(x(0)); case "abs": return Math.Abs(x(0)); }
            throw new ArgumentException("Unknown function " + n.Text);
        }

        // ------------------------------------------------------------------ writing

        private static readonly Dictionary<string, string> Greek = new Dictionary<string, string> { { "alpha", "α" }, { "beta", "β" }, { "gamma", "γ" }, { "delta", "δ" }, { "epsilon", "ε" }, { "zeta", "ζ" }, { "eta", "η" }, { "theta", "θ" }, { "kappa", "κ" }, { "lambda", "λ" }, { "mu", "μ" }, { "nu", "ν" }, { "pi", "π" }, { "rho", "ρ" }, { "sigma", "σ" }, { "tau", "τ" }, { "phi", "φ" }, { "psi", "ψ" }, { "omega", "ω" }, { "Sigma", "Σ" }, { "Omega", "Ω" } };

        /// <summary>A number as it is printed: four figures, never a power of ten below a million.</summary>
        public static string Number(double x)
        {
            if (double.IsNaN(x)) return "–"; if (double.IsInfinity(x)) return "∞"; if (x == 0) return "0"; double a = Math.Abs(x); if (a >= 1e6 || a < 1e-3) { int p = (int)Math.Floor(Math.Log10(a)); double m = Math.Round(x / Math.Pow(10, p), 3); if (Math.Abs(m) >= 10) { m /= 10; p++; } return m.ToString("0.###", CultureInfo.InvariantCulture) + "e" + p; }
            int d = Math.Max(0, 3 - (int)Math.Floor(Math.Log10(a))); return Math.Round(x, Math.Min(d, 10)).ToString("0." + new string('#', Math.Min(d, 10)), CultureInfo.InvariantCulture);
        }
        private static string Esc(string s) { return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }
        private static string NumberMl(double x) { string t = Number(x), minus = t.StartsWith("-") ? "<mo>−</mo>" : ""; t = t.TrimStart('-'); int e = t.IndexOf('e'); return minus + (e < 0 ? "<mn>" + t + "</mn>" : "<mn>" + t.Substring(0, e) + "</mn><mo>·</mo><msup><mn>10</mn><mn>" + t.Substring(e + 1).Replace("-", "−") + "</mn></msup>"); }
        private static string NumberTex(double x) { string t = Number(x); if (t == "–") return "\\text{--}"; if (t == "∞") return "\\infty"; int e = t.IndexOf('e'); return e < 0 ? t : t.Substring(0, e) + " \\cdot 10^{" + t.Substring(e + 1) + "}"; }

        public static string NameMl(string name)
        {
            int k = name.IndexOf('_'); string a = k < 0 ? name : name.Substring(0, k), b = k < 0 ? "" : name.Substring(k + 1).Replace('.', ','), g; bool prime = a.EndsWith("'"); a = a.TrimEnd('\''); if (Greek.TryGetValue(a, out g)) a = g; string m = "<mi" + (a.Length > 1 ? " mathvariant=\"italic\"" : "") + ">" + Esc(a) + "</mi>"; if (prime) m = "<msup>" + m + "<mo>′</mo></msup>";
            return b.Length == 0 ? m : "<msub>" + m + "<mtext>" + Esc(string.Join(",", b.Split(',').Select(x => Greek.TryGetValue(x, out g) ? g : x))) + "</mtext></msub>";
        }
        public static string NameTex(string name)
        {
            int k = name.IndexOf('_'); string a = k < 0 ? name : name.Substring(0, k), b = k < 0 ? "" : name.Substring(k + 1).Replace('.', ','); string prime = a.EndsWith("'") ? "'" : ""; a = a.TrimEnd('\''); a = Greek.ContainsKey(a) ? "\\" + a : a.Length > 1 ? "\\mathit{" + a + "}" : a;
            return a + (b.Length == 0 ? "" : "_{" + string.Join(",", b.Split(',').Select(x => Greek.ContainsKey(x) ? "\\" + x : "\\mathrm{" + x + "}")) + "}") + prime;
        }

        private static int Rank(Node n) { return n.Kind == '+' || n.Kind == '-' || n.Kind == 'm' ? 1 : n.Kind == '*' ? 2 : n.Kind == '/' ? 4 : n.Kind == '^' ? 3 : 5; }
        /// <summary>values null: symbols; else numbers in their place.</summary>
        private static string Ml(Node n, IDictionary<string, double> v)
        {
            Func<Node, bool, string> part = (o, fence) => fence ? "<mrow><mo>(</mo>" + Ml(o, v) + "<mo>)</mo></mrow>" : "<mrow>" + Ml(o, v) + "</mrow>"; double d;
            switch (n.Kind)
            {
                case 'n': return "<mn>" + n.Text + "</mn>"; case 'v': return v != null && n.Text != "pi" && v.TryGetValue(n.Text, out d) ? d < 0 ? "<mrow><mo>(</mo>" + NumberMl(d) + "<mo>)</mo></mrow>" : NumberMl(d) : NameMl(n.Text);
                case 'm': return "<mo>−</mo>" + part(n.On[0], Rank(n.On[0]) < 2); case '+': return Ml(n.On[0], v) + "<mo>+</mo>" + Ml(n.On[1], v); case '-': return Ml(n.On[0], v) + "<mo>−</mo>" + part(n.On[1], Rank(n.On[1]) < 2);
                case '*': return part(n.On[0], Rank(n.On[0]) < 2) + (v != null || Digit(n) ? "<mo>·</mo>" : "<mspace width=\"0.12em\"/>") + part(n.On[1], Rank(n.On[1]) < 2);
                case '/': return "<mfrac>" + part(n.On[0], false) + part(n.On[1], false) + "</mfrac>"; case '^': return "<msup>" + part(n.On[0], Rank(n.On[0]) < 5 || v != null && Fence(n.On[0], v)) + part(n.On[1], false) + "</msup>";
            }
            if (n.Text == "sqrt") return "<msqrt>" + Ml(n.On[0], v) + "</msqrt>"; if (n.Text == "abs") return "<mrow><mo>|</mo>" + Ml(n.On[0], v) + "<mo>|</mo></mrow>"; return "<mi mathvariant=\"normal\">" + n.Text + "</mi><mrow><mo>(</mo>" + string.Join("<mo>;</mo>", n.On.Select(o => Ml(o, v))) + "<mo>)</mo></mrow>";
        }
        private static bool Fence(Node n, IDictionary<string, double> v) { double d; return n.Kind == 'v' && v.TryGetValue(n.Text, out d) && Number(d).Contains("e"); }
        private static string Tex(Node n, IDictionary<string, double> v)
        {
            Func<Node, bool, string> part = (o, fence) => fence ? "\\left(" + Tex(o, v) + "\\right)" : Tex(o, v); double d;
            switch (n.Kind)
            {
                case 'n': return n.Text; case 'v': return v != null && n.Text != "pi" && v.TryGetValue(n.Text, out d) ? d < 0 ? "(" + NumberTex(d) + ")" : NumberTex(d) : NameTex(n.Text);
                case 'm': return "-" + part(n.On[0], Rank(n.On[0]) < 2); case '+': return Tex(n.On[0], v) + " + " + Tex(n.On[1], v); case '-': return Tex(n.On[0], v) + " - " + part(n.On[1], Rank(n.On[1]) < 2);
                case '*': return part(n.On[0], Rank(n.On[0]) < 2) + (v != null || Digit(n) ? " \\cdot " : " \\, ") + part(n.On[1], Rank(n.On[1]) < 2);
                case '/': return "\\frac{" + Tex(n.On[0], v) + "}{" + Tex(n.On[1], v) + "}"; case '^': return "{" + part(n.On[0], Rank(n.On[0]) < 5 || v != null && Fence(n.On[0], v)) + "}^{" + Tex(n.On[1], v) + "}";
            }
            if (n.Text == "sqrt") return "\\sqrt{" + Tex(n.On[0], v) + "}"; if (n.Text == "abs") return "\\left|" + Tex(n.On[0], v) + "\\right|"; return "\\" + n.Text + "\\left(" + string.Join(";\\, ", n.On.Select(o => Tex(o, v))) + "\\right)";
        }

        // ------------------------------------------------------------------ on the screen

        /// <summary>A drawn part of a formula: width, height above and below the line it stands on.</summary>
        internal sealed class Box
        {
            public float W, Up, Down; public Action<Graphics, float, float, Color> How;
            public void Draw(Graphics g, float x, float y, Color c) { if (How != null) How(g, x, y, c); }
        }
        private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        private static Font Face(float px, bool italic) { string k = px.ToString("0.0", CultureInfo.InvariantCulture) + italic; Font f; if (!fonts.TryGetValue(k, out f)) fonts[k] = f = new Font("Cambria", Math.Max(7, px), italic ? FontStyle.Italic : FontStyle.Regular, GraphicsUnit.Pixel); return f; }
        private static Box Letters(Graphics g, string t, float px, bool italic)
        {
            Font f = Face(px, italic); StringFormat s = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap }; float a = f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);
            return new Box { W = g.MeasureString(t, f, 10000, s).Width + (italic ? px * 0.06f : 0), Up = px * 0.78f, Down = px * 0.24f, How = (h, x, y, c) => { using (Brush b = new SolidBrush(c)) h.DrawString(t, f, b, x, y - a, s); } };
        }
        private static Box Row(params Box[] parts) { return new Box { W = parts.Sum(p => p.W), Up = parts.Max(p => p.Up), Down = parts.Max(p => p.Down), How = (g, x, y, c) => { foreach (Box p in parts) { p.Draw(g, x, y, c); x += p.W; } } }; }
        private static Box Raised(Box a, Box b, float up) { return new Box { W = a.W + b.W, Up = Math.Max(a.Up, b.Up + up), Down = Math.Max(a.Down, b.Down - up), How = (g, x, y, c) => { a.Draw(g, x, y, c); b.Draw(g, x + a.W, y - up, c); } }; }
        private static Box Fenced(Graphics g, Box a, float px, char l, char r)
        {
            float w = px * 0.36f, up = a.Up + px * 0.05f, down = a.Down + px * 0.05f; Action<Graphics, float, float, Color, bool> arc = (h, x, y, c, open) => { using (Pen p = new Pen(c, Math.Max(1, px * 0.07f))) { float x0 = open ? x + w * 0.78f : x + w * 0.22f, x1 = open ? x + w * 0.2f : x + w * 0.8f; if (l == '|') h.DrawLine(p, x + w / 2, y - up, x + w / 2, y + down); else h.DrawBezier(p, x0, y - up, x1, y - up * 0.5f, x1, y + down * 0.5f, x0, y + down); } };
            return new Box { W = a.W + 2 * w, Up = up, Down = down, How = (h, x, y, c) => { arc(h, x, y, c, true); a.Draw(h, x + w, y, c); arc(h, x + w + a.W, y, c, false); } };
        }
        private static Box NumberBox(Graphics g, double x, float px)
        {
            string t = Number(x).Replace("-", "\u2212"); int e = t.IndexOf('e'); return e < 0 ? Letters(g, t, px, false) : Raised(Letters(g, t.Substring(0, e) + "\u00B710", px, false), Letters(g, t.Substring(e + 1), px * 0.68f, false), px * 0.4f);
        }
        public static Box NameBox(Graphics g, string name, float px)
        {
            int k = name.IndexOf('_'); string a = k < 0 ? name : name.Substring(0, k), b = k < 0 ? "" : name.Substring(k + 1).Replace('.', ','), l; string prime = a.EndsWith("'") ? "\u2032" : ""; a = a.TrimEnd('\''); if (Greek.TryGetValue(a, out l)) a = l;
            Box m = Letters(g, a + prime, px, true); return b.Length == 0 ? m : Raised(m, Letters(g, string.Join(",", b.Split(',').Select(x => Greek.TryGetValue(x, out l) ? l : x)), px * 0.7f, false), -px * 0.2f);
        }
        private static Box See(Graphics g, Node n, IDictionary<string, double> v, float px)
        {
            Func<Node, bool, Box> part = (o, fence) => { Box b = See(g, o, v, px); return fence ? Fenced(g, b, px, '(', ')') : b; }; Func<string, Box> sign = t => Letters(g, t, px, false); double d;
            switch (n.Kind)
            {
                case 'n': return sign(n.Text); case 'v': if (v == null || n.Text == "pi" || !v.TryGetValue(n.Text, out d)) return NameBox(g, n.Text, px); return d < 0 ? Fenced(g, NumberBox(g, d, px), px, '(', ')') : NumberBox(g, d, px);
                case 'm': return Row(sign("\u2212"), part(n.On[0], Rank(n.On[0]) < 2)); case '+': return Row(part(n.On[0], false), sign(" + "), part(n.On[1], false)); case '-': return Row(part(n.On[0], false), sign(" \u2212 "), part(n.On[1], Rank(n.On[1]) < 2));
                case '*': return Row(part(n.On[0], Rank(n.On[0]) < 2), sign(v != null || Digit(n) ? " \u00B7 " : "\u2009"), part(n.On[1], Rank(n.On[1]) < 2));
                case '/':
                    {
                        Box a = See(g, n.On[0], v, px * 0.92f), b = See(g, n.On[1], v, px * 0.92f); float w = Math.Max(a.W, b.W) + px * 0.3f, axis = px * 0.27f, gap = px * 0.12f;
                        return new Box { W = w + px * 0.16f, Up = axis + gap + a.Down + a.Up, Down = gap + b.Up + b.Down - axis, How = (h, x, y, c) => { x += px * 0.08f; using (Pen p = new Pen(c, Math.Max(1, px * 0.06f))) h.DrawLine(p, x, y - axis, x + w, y - axis); a.Draw(h, x + (w - a.W) / 2, y - axis - gap - a.Down, c); b.Draw(h, x + (w - b.W) / 2, y - axis + gap + b.Up, c); } };
                    }
                case '^': { Box a = part(n.On[0], Rank(n.On[0]) < 5 || v != null && Fence(n.On[0], v)), b = See(g, n.On[1], v, px * 0.68f); return Raised(a, b, Math.Max(px * 0.38f, a.Up - px * 0.4f)); }
            }
            if (n.Text == "sqrt")
            {
                Box a = See(g, n.On[0], v, px); float w = px * 0.62f, up = a.Up + px * 0.14f; return new Box { W = a.W + w + px * 0.1f, Up = up + 1, Down = a.Down, How = (h, x, y, c) => { using (Pen p = new Pen(c, Math.Max(1, px * 0.07f))) h.DrawLines(p, new[] { new PointF(x + px * 0.05f, y - px * 0.2f), new PointF(x + px * 0.18f, y - px * 0.28f), new PointF(x + px * 0.34f, y + a.Down), new PointF(x + w - px * 0.04f, y - up), new PointF(x + w + a.W + px * 0.06f, y - up) }); a.Draw(h, x + w, y, c); } };
            }
            List<Box> inside = new List<Box>(); foreach (Node o in n.On) { if (inside.Count > 0) inside.Add(sign("; ")); inside.Add(See(g, o, v, px)); } Box all = Row(inside.ToArray()); return n.Text == "abs" ? Fenced(g, all, px, '|', '|') : Row(sign(n.Text), Fenced(g, all, px, '(', ')'));
        }
        /// <summary>The formula, its numbers and the result, on as many lines as the room asks for; smaller where one part alone is too wide.</summary>
        public List<Box> Lines(Graphics g, IDictionary<string, double> v, double result, string unit, float px, float room)
        {
            Func<float, Box> eq = p => Letters(g, " = ", p, false); Func<Func<float, Box>, float, Box> fit = (make, w) => { Box b = make(px); return b.W <= w ? b : make(Math.Max(px * 0.62f, px * w / b.W)); }; float indent = px * 1.2f;
            Func<float, Box> symbols = p => Row(See(g, left, null, p), eq(p), See(g, right, null, p)), numbers = p => Row(eq(p), See(g, right, v, p)), end = p => Row(eq(p), NumberBox(g, result, p), Letters(g, string.IsNullOrEmpty(unit) ? "" : " " + unit, p, false));
            List<Box> r = new List<Box>(); if (right.Kind == 'n') { r.Add(fit(p => Row(symbols(p), Letters(g, string.IsNullOrEmpty(unit) ? "" : " " + unit, p, false)), room)); return r; } if (Plain) { r.Add(fit(p => Row(symbols(p), end(p)), room)); return r; }
            Box a = symbols(px), b2 = Row(numbers(px), end(px)); if (a.W + b2.W <= room) { r.Add(Row(a, b2)); return r; } r.Add(fit(symbols, room)); if (b2.W <= room - indent) r.Add(b2); else { r.Add(fit(numbers, room - indent)); Box last = r[r.Count - 1], e = end(px); if (last.W + e.W <= room - indent) r[r.Count - 1] = Row(last, e); else r.Add(e); } return r;
        }

        private bool Plain { get { return right.Kind == 'n' || right.Kind == 'v'; } }
        private static string UnitMl(string u) { return string.IsNullOrEmpty(u) ? "" : "<mspace width=\"0.25em\"/><mtext>" + Esc(u) + "</mtext>"; }
        internal static string UnitTex(string u) { return string.IsNullOrEmpty(u) ? "" : "\\;\\mathrm{" + u.Replace("²", "^{2}").Replace("³", "^{3}").Replace("⁴", "^{4}").Replace("·", "\\cdot ").Replace("%", "\\%").Replace(" ", "\\,") + "}"; }

        /// <summary>symbol = formula = formula with numbers = result unit.</summary>
        /// <summary>About how many characters stand beside each other; a fraction is as wide as its wider part.</summary>
        private static int Wide(Node n, IDictionary<string, double> v)
        {
            if (n.Kind == 'n') return n.Text.Length; if (n.Kind == 'v') return v == null || n.Text == "pi" ? Math.Max(1, n.Text.Replace("_", "").Replace(".", "").Length * 2 / 3) : Number(v[n.Text]).Length; if (n.Kind == '/') return n.On.Max(o => Wide(o, v)) + 1; return n.On.Sum(o => Wide(o, v)) + (n.Kind == 'f' ? n.Text.Length : 1) + (n.Kind == '+' || n.Kind == '-' ? 2 : 0);
        }
        /// <summary>Between symbols a product needs a dot when a number follows, "2 · 10³ V", or a fraction stands before.</summary>
        private static bool Digit(Node product) { Node l = product.On[0], r = product.On[1]; while (r.Kind == '^' || r.Kind == '*') r = r.On[0]; return r.Kind == 'n' || l.Kind == '/'; }
        /// <summary>How much smaller the line with the numbers has to be to fit the page.</summary>
        private double Fit(IDictionary<string, double> v) { return Math.Max(0.6, Math.Min(1, 60.0 / Math.Max(1, Wide(right, v) + 8))); }
        /// <summary>Symbols on one line, numbers on the next: when both do not fit beside each other.</summary>
        private bool Long(IDictionary<string, double> v) { return right.Kind != 'n' && !Plain && Wide(right, null) + Wide(right, v) > 46; }
        public string MathMl(IDictionary<string, double> v, double result, string unit) { double k = Math.Min(1, 58.0 / Math.Max(1, Wide(right, null))); return "<math display=\"block\"" + (k < 1 ? " style=\"font-size:" + (11.5 * k).ToString("0.0", CultureInfo.InvariantCulture) + "pt\"" : "") + "><mrow>" + Ml(left, null) + "<mo>=</mo>" + Ml(right, null) + (right.Kind == 'n' ? "" : (Plain ? "" : (Long(v) ? "</mrow></math><math display=\"block\"" + (Fit(v) < 1 ? " style=\"font-size:" + (11.5 * Fit(v)).ToString("0.0", CultureInfo.InvariantCulture) + "pt\"" : "") + "><mrow>" : "") + "<mo>=</mo>" + Ml(right, v)) + "<mo>=</mo>" + NumberMl(result)) + UnitMl(unit) + "</mrow></math>"; }
        public string Latex(IDictionary<string, double> v, double result, string unit) { return Tex(left, null) + " = " + Tex(right, null) + (right.Kind == 'n' ? "" : (Plain ? "" : Long(v) ? " \\\\\n& \\qquad " + (Fit(v) < 1 ? "\\scalebox{" + Fit(v).ToString("0.00", CultureInfo.InvariantCulture) + "}{$\\displaystyle = " + Tex(right, v) + "$}" : " = " + Tex(right, v)) : " = " + Tex(right, v)) + " = " + NumberTex(result)) + UnitTex(unit); }
    }
}
