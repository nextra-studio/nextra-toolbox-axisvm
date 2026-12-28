// A calculation report: headings, tables, formulas with numbers, checks and pictures. One content, three files: PDF for an appendix, LaTeX for Overleaf, and a web page.
// The PDF is printed by Microsoft Edge, which is part of Windows and sets the formulas itself. C# 5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Nextra.Report
{
    internal sealed class ReportPaper
    {
        private sealed class Block { public Func<string> Html; public Func<string, string> Tex; }   // Tex gets the name for picture files without ending
        /// <summary>The same content for a window: h heading, t text, n note, g table (Head null: facts), s formula, c check (Unit: use and verdict).</summary>
        public sealed class Item { public char Kind; public string Text = "", Unit = "", Clause = "", Align = ""; public string[] Head; public List<string[]> Rows; public Formula Formula; public Dictionary<string, double> Values; public double Result; public bool? Good; }
        public readonly List<Item> Items = new List<Item>();
        private void See(char kind, string text) { Items.Add(new Item { Kind = kind, Text = text }); }
        private readonly List<Block> blocks = new List<Block>(); private readonly List<Bitmap> pictures = new List<Bitmap>(); private int chapter, section;
        public string Title, Line; public readonly List<KeyValuePair<string, string>> About = new List<KeyValuePair<string, string>>();
        /// <summary>Formulas whose value is not the one that the tool calculated. A report with any is not saved.</summary>
        public readonly List<string> Wrong = new List<string>(); public int Formulas { get; private set; }

        /// <param name="model">path of the model; only the name of the file is printed</param>
        public ReportPaper(string title, string line, string model)
        {
            Title = title; Line = line; About.Add(new KeyValuePair<string, string>("Model", string.IsNullOrEmpty(model) ? "not saved yet" : Path.GetFileName(model))); About.Add(new KeyValuePair<string, string>("Date", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
            Version v = typeof(ReportPaper).Assembly.GetName().Version; About.Add(new KeyValuePair<string, string>("Made with", "Nextra Toolbox for AxisVM " + v.Major + "." + v.Minor + "." + v.Build));
        }

        // ------------------------------------------------------------------ content

        private void Add(Func<string> html, Func<string, string> tex) { blocks.Add(new Block { Html = html, Tex = tex }); }
        public void Chapter(string t) { chapter++; section = 0; string n = chapter + " "; See('h', t); Add(() => "<h2>" + H(n + t) + "</h2>", p => "\\section{" + T(t) + "}"); }
        public void Section(string t) { section++; string n = chapter + "." + section + " "; See('h', t); Add(() => "<h3>" + H(n + t) + "</h3>", p => "\\subsection{" + T(t) + "}"); }
        public void Head(string t) { See('h', t); Add(() => "<h4>" + H(t) + "</h4>", p => "\\paragraph{" + T(t) + "}\\mbox{}\\\\"); }
        public void Text(string t) { if (string.IsNullOrEmpty(t)) return; See('t', t); Add(() => "<p>" + H(t) + "</p>", p => T(t) + "\n"); }
        public void Note(string t) { if (string.IsNullOrEmpty(t)) return; See('n', t); Add(() => "<p class=\"note\">" + H(t) + "</p>", p => "\\begin{quote}\\small " + T(t) + "\\end{quote}"); }
        public void Notes(IEnumerable<string> all) { List<string> each = (all ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList(); foreach (string t in each) See('n', t); if (each.Count > 0) Add(() => "<div class=\"note\">" + string.Join("", each.Select(t => "<p>" + H(t) + "</p>")) + "</div>", p => "\\begin{quote}\\small " + string.Join("\n\n", each.Select(T)) + "\\end{quote}"); }

        /// <summary>Names and values, two columns. A name that starts with $ is a symbol.</summary>
        public void Facts(params string[] pairs) { List<string[]> r = new List<string[]>(); for (int i = 0; i + 1 < pairs.Length; i += 2) if (!string.IsNullOrEmpty(pairs[i + 1])) r.Add(new[] { pairs[i], pairs[i + 1] }); if (r.Count > 0) Grid(null, r, "ll", "facts"); }
        /// <param name="align">one letter per column: l left, r right, u a use in %, coloured</param>
        public void Table(string[] head, IEnumerable<string[]> rows, string align) { Grid(head, rows.ToList(), align, "grid"); }
        /// <summary>LaTeX does not break the cells of a table by itself. A table wider than the page (482 pt) gets small letters, and its widest text columns get a width to break in.</summary>
        private static string Columns(string[] head, List<string[]> rows, string align, out bool tight)
        {
            Func<string, int> size = x => System.Text.RegularExpressions.Regex.Replace(CellTex(x), @"\\[a-zA-Z]+|[{}$\\]", "").Length; int n = align.Length; double[] w = Enumerable.Range(0, n).Select(i => (double)rows.Select(r => i < r.Length ? size(r[i]) : 0).Concat(new[] { head == null ? 0 : size(head[i]) }).Max()).ToArray();
            tight = w.Sum() * 5.2 + 12 * n > 482; if (!tight) return string.Concat(align.Select(c => c == 'l' ? "l" : "r")); double room = 482 - 6 * n; w = w.Select(x => x * 4.4 + 2).ToArray(); double[] full = (double[])w.Clone();
            for (int k = 0; k < 200 && w.Sum() > room; k++) { int most = -1; for (int i = 0; i < n; i++) if (align[i] == 'l' && w[i] > 45 && (most < 0 || w[i] > w[most])) most = i; if (most < 0) break; w[most] = Math.Max(45, w[most] - 5); }
            return string.Concat(Enumerable.Range(0, n).Select(i => w[i] < full[i] ? ">{\\raggedright\\arraybackslash}p{" + w[i].ToString("0", CultureInfo.InvariantCulture) + "pt}" : align[i] == 'l' ? "l" : "r"));
        }
        private void Grid(string[] head, List<string[]> rows, string align, string kind)
        {
            Items.Add(new Item { Kind = 'g', Head = head, Rows = rows, Align = align });
            Add(() =>
            {
                StringBuilder b = new StringBuilder("<table class=\"" + kind + "\">"); if (head != null) b.Append("<thead><tr>" + string.Join("", head.Select((x, i) => "<th class=\"" + (align[i] == 'l' ? "l" : "r") + "\">" + Cell(x) + "</th>")) + "</tr></thead>"); b.Append("<tbody>");
                foreach (string[] r in rows) b.Append("<tr>" + string.Join("", r.Select((x, i) => "<td class=\"" + (align[i] == 'l' ? "l" : "r") + (align[i] == 'u' ? Over(x) ? " bad" : " ok" : "") + "\">" + Cell(x) + "</td>")) + "</tr>"); return b.Append("</tbody></table>").ToString();
            }, p =>
            {
                bool tight = false; string cols = kind == "facts" ? "lp{0.6\\linewidth}" : Columns(head, rows, align, out tight); StringBuilder b = new StringBuilder((tight ? "{\\footnotesize\\setlength{\\tabcolsep}{3pt}\n" : "") + "\\begin{longtable}{" + cols + "}\n\\toprule\n"); if (head != null) b.Append(string.Join(" & ", head.Select(x => CellTex(x))) + " \\\\\n\\midrule\n\\endhead\n");
                foreach (string[] r in rows) b.Append(string.Join(" & ", r.Select(x => CellTex(x))) + " \\\\\n"); return b.Append("\\bottomrule\n\\end{longtable}" + (tight ? "}" : "")).ToString();
            });
        }
        internal static bool Over(string x) { double d; return double.TryParse((x ?? "").Replace("%", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d > 100.0001 : x != "OK"; }
        private static string Cell(string x) { x = x ?? ""; return x.StartsWith("$") ? "<math><mrow>" + Formula.NameMl(x.Substring(1)) + "</mrow></math>" : Power.Replace(H(x), "$1·10<sup>$2</sup>"); }
        private static readonly System.Text.RegularExpressions.Regex Power = new System.Text.RegularExpressions.Regex(@"(?<![\w.])(-?\d(?:\.\d+)?)e(-?\d+)(?!\w)");
        private static string CellTex(string x) { x = x ?? ""; return x.StartsWith("$") ? "$" + Formula.NameTex(x.Substring(1)) + "$" : string.Join("", Power.Split(x).Select((s, i) => i % 3 == 0 ? T(s) : i % 3 == 1 ? "$" + s : " \\cdot 10^{" + s + "}$")); }

        /// <summary>
        /// One step of the calculation. values: name, number, name, number, in the units that the formula needs. was: what the tool itself calculated; the printed formula must give the same.
        /// </summary>
        public double Step(string formula, string unit, string clause, double was, params object[] values)
        {
            Formula f = new Formula(formula); Dictionary<string, double> v = new Dictionary<string, double>(); for (int i = 0; i + 1 < values.Length; i += 2) v[(string)values[i]] = Convert.ToDouble(values[i + 1], CultureInfo.InvariantCulture); double r = f.Value(v); Formulas++;
            if (double.IsNaN(r) || Math.Abs(r - was) > 1e-4 * Math.Max(1e-9, Math.Abs(was))) Wrong.Add(formula + " gives " + Formula.Number(r) + ", the tool has " + Formula.Number(was)); string note = clause ?? ""; Items.Add(new Item { Kind = 's', Formula = f, Values = v, Result = r, Unit = unit ?? "", Clause = note });
            Add(() => "<div class=\"step\"><div class=\"m\">" + f.MathMl(v, r, unit) + "</div><div class=\"c\">" + H(note) + "</div></div>", p => "\\begin{flalign*}\n& " + f.Latex(v, r, unit) + " &" + (note.Length > 0 ? " \\text{" + T(note) + "}" : "") + "\n\\end{flalign*}"); return r;
        }

        /// <summary>Effect, limit and use. A NaN limit: the check could not be done, and why.</summary>
        public void Check(string name, string clause, double ed, double rd, string unit, string why = "")
        {
            bool done = !double.IsNaN(rd) && rd > 0; double use = done ? Math.Abs(ed) / rd : double.NaN; string a = Formula.Number(Math.Abs(ed)), b = Formula.Number(rd), verdict = !done ? "not checked" : use <= 1 ? "OK" : "NOT OK", pct = done ? (100 * use).ToString("0.0", CultureInfo.InvariantCulture) + " %" : "", rest = (string.IsNullOrEmpty(clause) ? "" : clause) + (string.IsNullOrEmpty(why) ? "" : (string.IsNullOrEmpty(clause) ? "" : ". ") + why); string cls = !done ? "open" : use <= 1 ? "good" : "fail";
            Items.Add(new Item { Kind = 'c', Text = name, Clause = rest, Good = done ? use <= 1 : (bool?)null, Unit = (done ? a + " / " + b + " " + unit + " = " + pct + "   " : "") + verdict });
            Add(() => "<div class=\"check " + cls + "\"><b>" + H(name) + "</b><span>" + (done ? H(a + " / " + b + " " + unit + " = ") + "<b>" + pct + "</b>" : "") + "</span><i>" + verdict + "</i><small>" + H(rest) + "</small></div>",
                p => "\\noindent\\textbf{" + T(name) + "}" + (done ? ": $" + a + (use <= 1 ? " \\leq " : " > ") + b + Formula.UnitTex(unit) + "$, " + T(pct) : "") + " --- \\textbf{" + verdict + "}" + (rest.Length > 0 ? " {\\small " + T(rest) + "}" : "") + "\\\\");
        }

        /// <summary>The report keeps the picture and disposes it. width: part of the page, 0 to 1.</summary>
        public void Picture(Bitmap b, string caption, double width = 1)
        {
            int k = pictures.Count + 1; pictures.Add(b); Add(() => "<figure><img style=\"width:" + (100 * width).ToString("0", CultureInfo.InvariantCulture) + "%\" src=\"data:image/png;base64," + Convert.ToBase64String(Png(b)) + "\"><figcaption>" + H("Figure " + k + ": " + caption) + "</figcaption></figure>",
                p => "\\begin{figure}[htbp]\n\\centering\n\\includegraphics[width=" + width.ToString("0.##", CultureInfo.InvariantCulture) + "\\linewidth]{" + p + "-" + k + ".png}\n\\caption{" + T(caption) + "}\n\\end{figure}");
        }
        /// <summary>A control as a picture.</summary>
        public static Bitmap Shot(System.Windows.Forms.Control c) { Nextra.Ui.View3D v = c as Nextra.Ui.View3D; if (v != null) return v.Picture(); Bitmap b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)); c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); return b; }
        private static byte[] Png(Bitmap b) { using (MemoryStream m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); } }

        private static string H(string s) { return System.Net.WebUtility.HtmlEncode(s ?? ""); }
        private static string T(string s)
        {
            StringBuilder b = new StringBuilder(); foreach (char c in s ?? "") { int g = "αβγδεζηθκλμνπρστφψωΣΩ".IndexOf(c); if (g >= 0) b.Append("$\\" + "alpha beta gamma delta epsilon zeta eta theta kappa lambda mu nu pi rho sigma tau phi psi omega Sigma Omega".Split(' ')[g] + "$"); else if ("#%&_$".IndexOf(c) >= 0) b.Append("\\" + c); else if (c == '{' || c == '}') b.Append("\\" + c); else if (c == '\\') b.Append("\\textbackslash{}"); else if (c == '^') b.Append("\\^{}"); else if (c == '~') b.Append("\\~{}"); else if ("²³⁴".IndexOf(c) >= 0) b.Append("$^{" + (c == '²' ? 2 : c == '³' ? 3 : 4) + "}$"); else if (c == '≤') b.Append("$\\leq$"); else if (c == '≥') b.Append("$\\geq$"); else if (c == '√') b.Append("$\\surd$"); else if (c == '·') b.Append("$\\cdot$"); else if (c == '×') b.Append("$\\times$"); else if (c == '−') b.Append("$-$"); else if (c == '′') b.Append("$'$"); else if (c == '∞') b.Append("$\\infty$"); else if (c == '°') b.Append("$^{\\circ}$"); else if (c == '₁') b.Append("$_{1}$"); else if (c == '₂') b.Append("$_{2}$"); else if (c == '→') b.Append("$\\rightarrow$"); else if (c == '§') b.Append("\\S{}"); else if (c == 'ƒ') b.Append("f"); else b.Append(c); } return b.ToString();
        }

        // ------------------------------------------------------------------ files

        private const string Style = "@page{size:A4;margin:18mm 17mm 18mm 20mm}*{box-sizing:border-box}body{font:9.6pt/1.42 'Segoe UI',Arial,sans-serif;color:#0E1A2B;margin:0 auto;max-width:176mm;-webkit-print-color-adjust:exact;print-color-adjust:exact}h1{font-size:19pt;font-weight:600;margin:0}header p{margin:1mm 0 4mm;color:#54616F}h2{font-size:13.5pt;font-weight:600;margin:8mm 0 2.5mm;padding-bottom:1mm;border-bottom:.35mm solid #1D43C4}h3{font-size:11pt;font-weight:600;margin:6mm 0 2mm}h4{font-size:9.6pt;font-weight:600;margin:4mm 0 1mm}h2,h3,h4{break-after:avoid}" +
            "table{border-collapse:collapse;width:100%;margin:2mm 0 4mm;font-size:8.8pt}td,th{padding:1mm 2mm;border-bottom:.2mm solid #D5DDE6;vertical-align:top}th{font-weight:600;border-bottom:.35mm solid #6B7A8E;background:#F3F6FA}.l{text-align:left}.r{text-align:right;white-space:nowrap}tr{break-inside:avoid}thead{display:table-header-group}.facts td:first-child{width:52mm;color:#3F4D61}.facts td:last-child{font-weight:500}.ok{color:#136C33;font-weight:600}.bad{color:#C0271B;font-weight:600}" +
            "math{font-family:'Cambria Math',math;font-size:11.5pt}.step{display:flex;align-items:center;padding:1.5mm 0;break-inside:avoid}.step .m{flex:1;min-width:0;padding-left:5mm}.step .m math+math{margin:2mm 0 0 7mm}.step math{text-align:left;display:block math;margin:0;width:max-content}.step .c{flex:none;width:34mm;text-align:right;color:#54616F;font-size:8.4pt}" +
            ".check{display:grid;grid-template-columns:1fr auto 26mm;gap:0 4mm;align-items:baseline;margin:2.5mm 0;padding:1.8mm 3mm;border:.2mm solid #C4CFDB;border-left:1.1mm solid;break-inside:avoid}.check i{font-style:normal;font-weight:600;text-align:right}.check small{grid-column:1/4;color:#54616F}.good{border-left-color:#136C33}.good i{color:#136C33}.fail{border-left-color:#C0271B}.fail i{color:#C0271B}.open{border-left-color:#8F5200}.open i{color:#8F5200}.note p{margin:0.8mm 0}.note{margin:2.5mm 0;padding:1.6mm 3mm;background:#F6F1E8;border-left:1.1mm solid #8F5200;break-inside:avoid}figure{margin:3mm 0 4mm;text-align:center;break-inside:avoid}figure img{max-height:105mm;object-fit:contain}figcaption{color:#54616F;font-size:8.6pt;margin-top:1mm}@media screen{body{padding:14mm 0}}";

        public string Html()
        {
            StringBuilder b = new StringBuilder("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>" + H(Title) + "</title><style>" + Style + "</style></head><body>\n<header><h1>" + H(Title) + "</h1><p>" + H(Line) + "</p></header>\n<table class=\"facts\"><tbody>" + string.Join("", About.Select(a => "<tr><td>" + H(a.Key) + "</td><td>" + H(a.Value) + "</td></tr>")) + "</tbody></table>\n"); foreach (Block x in blocks) b.Append(x.Html()).Append('\n'); return b.Append("<p class=\"note\">" + H(Nextra.Ui.Agreement.Short) + "</p></body></html>\n").ToString();
        }

        /// <summary>A whole document; what stands between the two marks can be pasted into another one.</summary>
        public string Latex(string name)
        {
            StringBuilder b = new StringBuilder("% " + Title + ". Packages: amsmath, array, booktabs, longtable, graphicx.\n\\documentclass[a4paper,10pt]{article}\n\\usepackage[utf8]{inputenc}\n\\usepackage[T1]{fontenc}\n\\usepackage[margin=20mm]{geometry}\n\\usepackage{amsmath,array,booktabs,longtable,graphicx}\n\\setlength{\\parindent}{0pt}\n\\begin{document}\n% ---- copy from here for an appendix ----\n\\section*{" + T(Title) + "}\n" + T(Line) + "\n\n\\begin{longtable}{lp{0.6\\linewidth}}\n" + string.Join("", About.Select(a => T(a.Key) + " & " + T(a.Value) + " \\\\\n")) + "\\end{longtable}\n\n");
            foreach (Block x in blocks) b.Append(x.Tex(name)).Append("\n\n"); b.Append("\\begin{quote}\\small " + T(Nextra.Ui.Agreement.Short) + "\\end{quote}\n"); return b.Append("% ---- to here ----\n\\end{document}\n").ToString();
        }

        /// <summary>Saves by the ending of the name: .pdf, .tex (with its pictures beside it) or .html. Returns the file made, which is a web page when there is no Edge to print with.</summary>
        public string Save(string file, out string remark)
        {
            remark = ""; if (Wrong.Count > 0) throw new InvalidOperationException("The report was not saved, because a printed formula does not give the result of the tool: " + string.Join("; ", Wrong.Take(3)) + ". Please report this.");
            string end = Path.GetExtension(file).ToLowerInvariant(); if (end == ".html" || end == ".htm") { File.WriteAllText(file, Html(), new UTF8Encoding(false)); return file; }
            if (end == ".tex") { string stem = Path.GetFileNameWithoutExtension(file), plain = new string(stem.Select(c => c < 128 && (char.IsLetterOrDigit(c) || c == '-') ? c : '-').ToArray()), own = plain; string before = File.Exists(file) ? File.ReadAllText(file) : "";
                for (int n = 2; Enumerable.Range(1, pictures.Count).Any(i => File.Exists(Path.Combine(Path.GetDirectoryName(file), plain + "-" + i + ".png"))) && !before.Contains("{" + plain + "-1.png}"); n++) plain = own + "-v" + n;   // the pictures of another report stay
                File.WriteAllText(file, Latex(plain), new UTF8Encoding(false)); for (int i = 0; i < pictures.Count; i++) File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(file), plain + "-" + (i + 1) + ".png"), Png(pictures[i])); if (pictures.Count > 0) remark = "Its " + pictures.Count + " pictures are beside it."; return file; }
            string room = Path.Combine(Path.GetTempPath(), "NextraReport-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(room);
            try
            {
                string page = Path.Combine(room, "report.html"), made = Path.Combine(room, "report.pdf"), why; File.WriteAllText(page, Html(), new UTF8Encoding(false)); if (Print(page, made, room, out why)) { File.Copy(made, file, true); return file; }
                string web = Path.ChangeExtension(file, ".html"); for (int n = 2; File.Exists(web); n++) web = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "-" + n + ".html"); File.WriteAllText(web, Html(), new UTF8Encoding(false)); remark = why + " The report was saved as a web page; print it to PDF from a browser."; return web;
            }
            finally { for (int i = 0; i < 10; i++) try { Directory.Delete(room, true); break; } catch { System.Threading.Thread.Sleep(200); } }
        }

        private static string Edge()
        {
            foreach (Microsoft.Win32.RegistryKey root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser }) foreach (string app in new[] { "msedge.exe", "chrome.exe" }) try { using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + app)) { string p = k == null ? null : k.GetValue("") as string; if (p != null && File.Exists(p.Trim('"'))) return p.Trim('"'); } } catch { } return null;
        }
        private static bool Print(string page, string pdf, string room, out string why)
        {
            why = "Microsoft Edge was not found on this PC."; string edge = Edge(); if (edge == null) return false; why = "Microsoft Edge did not print the report.";
            ProcessStartInfo s = new ProcessStartInfo(edge, "--headless --disable-gpu --no-first-run --disable-extensions --no-pdf-header-footer --user-data-dir=\"" + Path.Combine(room, "profile") + "\" --print-to-pdf=\"" + pdf + "\" \"" + new Uri(page).AbsoluteUri + "\"") { UseShellExecute = false, CreateNoWindow = true };
            try { using (Process p = Process.Start(s)) if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return false; } } catch (Exception ex) { why = "Microsoft Edge did not start: " + ex.Message; return false; }
            long size = -1; for (int i = 0; i < 50; i++) { long now = File.Exists(pdf) ? new FileInfo(pdf).Length : 0; if (now > 0 && now == size) return true; size = now; System.Threading.Thread.Sleep(200); } return false;
        }
    }
}
