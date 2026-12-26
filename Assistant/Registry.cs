using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using AxisVM;
using AxisVM_plugin.Core;

namespace Nextra.Assistant
{
    /// <summary>Something the caller can put right; the message says how.</summary>
    public sealed class Problem : Exception { public Problem(string message) : base(message) { } }

    /// <summary>The one place of the toolbox version; the add-on and the server compare it.</summary>
    public static class Toolbox { public const string Version = "1.4.0"; }

    public enum Kind { Text, Number, Whole, Flag, Choice, Ids, Texts, Numbers, File }

    /// <summary>One argument of a tool. The unit belongs in the name (width_mm).</summary>
    public sealed class Arg
    {
        public string Name, Line, Default = ""; public Kind Kind; public bool Required;
        public string[] Choices; public double Min = double.NegativeInfinity, Max = double.PositiveInfinity;
        /// <summary>Ids: "lines", "members", "nodes", "panels", "domains" or "supports".</summary>
        public string Of;
        /// <summary>Another name that is understood too, because a sister tool calls it so.</summary>
        public string Also;

        public Arg(string name, Kind kind, string line) { Name = name; Kind = kind; Line = line; }
        public static Arg Choice(string name, string line, params string[] choices) { return new Arg(name, Kind.Choice, line) { Choices = choices }; }
        public static Arg Ids(string name, string of, string line = null)
        {
            return new Arg(name, Kind.Ids, (line == null ? "" : line + " ") + "AxisVM " + of + ": numbers [1,2,5], \"1-4, 8\", \"all\" or \"selected\".") { Of = of, Default = "selected" };
        }
        /// <summary>The calculation as a document; the same two arguments for every tool that checks something. each: what there can be several of.</summary>
        public static Arg[] Report(string each)
        {
            Arg file = new Arg("report", Kind.File, "Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html."); return each == null ? new[] { file } : new[] { file, new Arg("report_all", Kind.Flag, "true: every " + each + " in full in the report; else the worst one, with all of them in the summary.").Or("false") };
        }
        /// <summary>The loads that vibrate with a floor; the same for every tool that needs them.</summary>
        public static Arg MassLoads() { return new Arg("mass_loads", Kind.Texts, "Vibration: the load cases that lie on the floor, as \"name\" or \"name: percent\", such as [\"G\", \"Q homes: 10\"]. Without a percent: dead load 100, every other load 10 (EN 1995-1-1:2025, 9.3.1.2). No roof load, snow or wind. Left out: as ticked in the window, else dead load 100 and live load on floors 10; the answer says which."); }
        public static Arg DryRun(string line = "true: only say what would happen; the model stays as it is.") { return new Arg("dry_run", Kind.Flag, line) { Default = "false" }; }
        public Arg Called(string also) { Also = also; return this; }
        public Arg Need() { Required = true; Default = ""; return this; }
        public Arg Or(string value) { Default = value; return this; }
        public Arg Between(double min, double max) { Min = min; Max = max; return this; }

        internal JsonValue Schema()
        {
            JsonValue s = JsonValue.Obj(); string[] types;
            switch (Kind)
            {
                case Kind.Number: types = new[] { "number" }; break;
                case Kind.Whole: types = new[] { "integer" }; break;
                case Kind.Flag: types = new[] { "boolean" }; break;
                case Kind.Ids: types = new[] { "array", "string", "integer" }; break;
                case Kind.Texts: case Kind.Numbers: types = new[] { "array", "string", "number" }; break;
                default: types = new[] { "string" }; break;
            }
            JsonValue t = JsonValue.Arr(); foreach (string x in types) t.Add(JsonValue.Str(x));
            s.Set("type", types.Length == 1 ? JsonValue.Str(types[0]) : t);
            if (Choices != null) { JsonValue e = JsonValue.Arr(); foreach (string c in Choices) e.Add(JsonValue.Str(c)); s.Set("enum", e); }
            if (!double.IsInfinity(Min)) s.Set("minimum", JsonValue.Num(Min));
            if (!double.IsInfinity(Max)) s.Set("maximum", JsonValue.Num(Max));
            return s.Set("description", JsonValue.Str(Line + (Default.Length > 0 ? " Default: " + Default + "." : "")));
        }
    }

    public sealed class Example
    {
        public string Line, Args;
        public Example(string line, string args) { Line = line; Args = args; }
    }

    /// <summary>
    /// One tool. Everything about it is in its own class in the folder Tools: the list, the search, the help, the MCP
    /// schema, the reference of the skill and the checks are all made from here.
    /// </summary>
    public abstract class Tool
    {
        public string Name, Line, Words = "", Group = "";
        public Arg[] Args = new Arg[0]; public Example[] Examples = new Example[0];
        /// <summary>What a caller has to know that the arguments do not say. One sentence each.</summary>
        public string[] Notes = new string[0];
        /// <summary>It changes the model or writes a file. Not available in read-only mode; dry_run is.</summary>
        public bool Writes;
        /// <summary>It works without AxisVM (on files).</summary>
        public bool Offline;
        public int Seconds = 120;
        public abstract void Run(Call c);
    }

    public static class Registry
    {
        public static readonly List<Tool> All = Assembly.GetExecutingAssembly().GetTypes().Where(t => !t.IsAbstract && typeof(Tool).IsAssignableFrom(t))
            .Select(t => (Tool)Activator.CreateInstance(t)).OrderBy(t => t.Group, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();

        public static bool ReadOnly { get { return string.Equals(Environment.GetEnvironmentVariable("NEXTRA_MODE"), "ask", StringComparison.OrdinalIgnoreCase); } }

        private static string Plain(string s) { return new string((s ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_'); }

        public static Tool Find(string name)
        {
            string n = Plain(name); if (n.StartsWith("axt_")) n = n.Substring(4);
            Tool t = All.FirstOrDefault(x => x.Name == n);
            if (t != null) return t;
            throw new Problem("There is no tool \"" + name + "\"." + Suggest(n, All.Select(x => x.Name)) + " Tools: " + string.Join(", ", All.Select(x => x.Name)) + ".");
        }

        private static string Nearest(string given, IEnumerable<string> names)
        {
            string best = names.OrderBy(x => Distance(given, x)).FirstOrDefault();
            return best != null && Distance(given, best) <= Math.Max(2, given.Length / 2) ? best : null;
        }
        private static string Suggest(string given, IEnumerable<string> names) { string best = Nearest(given, names); return best == null ? "" : " Did you mean \"" + best + "\"?"; }

        // ---- one way to write a call, at every entrance

        /// <summary>How the caller reached this program: "mcp", "lib" (the script axisvm_toolbox of nextra.rhinogh and nextra.axisvm) or "line" (a terminal). Examples are written so that they can be copied there.</summary>
        public static string Entrance = Environment.GetEnvironmentVariable("NEXTRA_ENTRANCE") == "lib" ? "lib" : "line";

        public static string Written(Tool t, string args)
        {
            return Entrance == "mcp" ? "axt_run {\"tool\": \"" + t.Name + "\", \"args\": " + args + "}" : Entrance == "lib" ? "run {\"lib\": \"axisvm_toolbox\", \"args\": {\"call\": \"run\", \"tool\": \"" + t.Name + "\", \"args\": " + args + "}}" : t.Name + " " + args;
        }
        private static string HelpOn(string tool) { return Entrance == "mcp" ? "axt_help {\"tool\": \"" + tool + "\"}" : Entrance == "lib" ? "run {\"lib\": \"axisvm_toolbox\", \"args\": {\"call\": \"help\", \"tool\": \"" + tool + "\"}}" : "help " + tool; }

        /// <summary>A call may be one line: "joist_check lines=3-8 method=eurocode", with "..." around a value with spaces, or "joist_check {json}". The rest of the line joins the arguments that came beside it.</summary>
        public static string Line(string call, ref JsonValue args)
        {
            string s = (call ?? "").Trim(); int at = s.IndexOfAny(new[] { ' ', '\t', '\n', '{' }); if (args != null && args.Type == JsonValue.JsonType.String) args = Words(args.StringValue); if (at < 0) return s;
            JsonValue rest = Words(s.Substring(at)); if (args != null && !args.IsNull) { if (args.Type != JsonValue.JsonType.Object) throw new Problem("args must be an object."); foreach (KeyValuePair<string, JsonValue> kv in args.ObjectValue) rest.Set(kv.Key, kv.Value); } args = rest; return s.Substring(0, at);
        }
        /// <summary>name=value name="a value" flag, or JSON.</summary>
        public static JsonValue Words(string s)
        {
            s = (s ?? "").Trim(); if (s.Length == 0) return JsonValue.Obj(); if (s.StartsWith("{")) try { return JsonValue.Parse(s); } catch (Exception ex) { throw new Problem("The arguments are not valid JSON: " + ex.Message); }
            List<string> words = new List<string>(); StringBuilder w = new StringBuilder(); bool quoted = false; int deep = 0;
            foreach (char c in s) { if (c == '"') quoted = !quoted; if (!quoted) deep += c == '[' || c == '{' ? 1 : c == ']' || c == '}' ? -1 : 0; if (char.IsWhiteSpace(c) && !quoted && deep <= 0) { if (w.Length > 0) words.Add(w.ToString()); w.Clear(); } else w.Append(c); }
            if (quoted) throw new Problem("A quotation mark is missing in: " + s); if (w.Length > 0) words.Add(w.ToString()); return Words(words);
        }
        public static JsonValue Words(IEnumerable<string> words)
        {
            JsonValue o = JsonValue.Obj();
            foreach (string word in words)
            {
                string x = word.StartsWith("--") ? word.Substring(2) : word; int i = x.IndexOf('='); if (i == 0 || i < 0 && !x.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-')) throw new Problem("\"" + word + "\" is not name=value. Write for example lines=3-8 case=\"Live load\", or JSON.");
                if (i < 0) { o.Set(x, JsonValue.Bool(true)); continue; } string v = x.Substring(i + 1); JsonValue read = null; if (v.StartsWith("[") || v.StartsWith("{")) try { read = JsonValue.Parse(v); } catch { }
                o.Set(x.Substring(0, i), read ?? JsonValue.Str(v.Length > 1 && v.StartsWith("\"") && v.EndsWith("\"") ? v.Substring(1, v.Length - 2) : v));
            }
            return o;
        }

        internal static int Distance(string a, string b)
        {
            if (a.Length > 2 && (b.Contains(a) || a.Contains(b))) return 1;
            int[] row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int last = row[0]; row[0] = i;
                for (int j = 1; j <= b.Length; j++) { int up = row[j]; row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, last + (a[i - 1] == b[j - 1] ? 0 : 1)); last = up; }
            }
            return row[b.Length];
        }

        /// <summary>Other words for the same thing, taken when the tool has that argument and none of the given name.</summary>
        private static readonly Dictionary<string, string> Same = new Dictionary<string, string> { { "members", "lines" }, { "beams", "lines" }, { "joists", "lines" }, { "ribs", "lines" }, { "line", "lines" }, { "sheets", "domains" }, { "slabs", "domains" }, { "surfaces", "domains" }, { "walls", "domains" }, { "domain", "domains" }, { "pdf", "report" }, { "report_file", "report" }, { "report_path", "report" } };

        /// <summary>The arguments as the tool declares them: spelling, types, limits. All that is wrong is said at once, with the whole call put right.</summary>
        public static Dictionary<string, JsonValue> Check(Tool t, JsonValue given)
        {
            Dictionary<string, JsonValue> r = new Dictionary<string, JsonValue>();
            if (given == null || given.IsNull) given = JsonValue.Obj();
            if (given.Type == JsonValue.JsonType.String) try { given = JsonValue.Parse(given.StringValue); } catch { }   // arguments sent as text
            if (given.Type != JsonValue.JsonType.Object) throw new Problem("args must be an object, for example " + Written(t, t.Examples.Length > 0 ? t.Examples[0].Args : "{}"));
            List<string> wrong = new List<string>(); JsonValue right = JsonValue.Obj(); bool unknown = false;
            foreach (KeyValuePair<string, JsonValue> kv in given.ObjectValue)
            {
                Arg a = t.Args.FirstOrDefault(x => Plain(x.Name) == Plain(kv.Key)) ?? t.Args.FirstOrDefault(x => x.Also != null && Plain(x.Also) == Plain(kv.Key)); string same;
                if (a == null && Same.TryGetValue(Plain(kv.Key), out same)) a = t.Args.FirstOrDefault(x => x.Name == same && !given.ObjectValue.Keys.Any(k => Plain(k) == same));
                if (a == null)
                {
                    unknown = true; string best = Nearest(Plain(kv.Key), t.Args.Select(x => x.Name).Where(x => !given.ObjectValue.Keys.Any(k => Plain(k) == x))); wrong.Add(t.Name + " has no argument \"" + kv.Key + "\"." + (best == null ? "" : " Did you mean \"" + best + "\"?")); if (best == null || kv.Value == null || kv.Value.IsNull) continue;
                    a = t.Args.First(x => x.Name == best); try { right.Set(best, Fit(a, kv.Value)); } catch (Problem) { right.Set(best, JsonValue.Str(Gap(a))); } continue;
                }
                if (kv.Value == null || kv.Value.IsNull) continue;
                try { r[a.Name] = Fit(a, kv.Value); right.Set(a.Name, r[a.Name]); }
                catch (Problem ex) { wrong.Add(ex.Message); string near = a.Kind == Kind.Choice ? Nearest(Plain(kv.Value.AsString("")), a.Choices) : null; right.Set(a.Name, JsonValue.Str(near ?? Gap(a))); }
            }
            foreach (Arg a in t.Args)
                if (a.Required && !r.ContainsKey(a.Name))
                {
                    if (right[a.Name] != null) continue; wrong.Add(t.Name + " needs \"" + a.Name + "\": " + a.Line); right.Set(a.Name, JsonValue.Str(Gap(a)));
                }
            if (wrong.Count == 0) return r; string fix = right.ToLine();
            throw new Problem(string.Join(" ", wrong) + (unknown ? " Arguments: " + (t.Args.Length == 0 ? "none" : string.Join(", ", t.Args.Select(x => x.Name))) + "." : "") + "\nCorrected call: " + Written(t, fix) + (fix.Contains("<") ? "\nPut a value where < > stands." : ""));
        }
        /// <summary>What stands in a corrected call where only the caller knows the value.</summary>
        private static string Gap(Arg a)
        {
            switch (a.Kind)
            {
                case Kind.Number: case Kind.Whole: return "<" + (a.Kind == Kind.Whole ? "whole number" : "number") + (double.IsInfinity(a.Min) || double.IsInfinity(a.Max) ? "" : " " + F(a.Min) + " to " + F(a.Max)) + ">";
                case Kind.Flag: return "<true or false>"; case Kind.Choice: return "<" + string.Join(" | ", a.Choices) + ">"; case Kind.Ids: return "<numbers>"; case Kind.File: return "<whole path>"; default: return "<" + a.Name + ">";
            }
        }

        private static JsonValue Fit(Arg a, JsonValue v)
        {
            switch (a.Kind)
            {
                case Kind.Number: case Kind.Whole:
                    double d = v.AsDouble(double.NaN);
                    if (double.IsNaN(d)) throw new Problem(a.Name + " must be a number" + (a.Name.Contains("_") ? " without the unit; the unit is in its name" : "") + ", not \"" + v.AsString("") + "\".");
                    if (a.Kind == Kind.Whole && Math.Abs(d - Math.Round(d)) > 1e-9) throw new Problem(a.Name + " must be a whole number.");
                    if (d < a.Min || d > a.Max) throw new Problem(a.Name + " must be " + (double.IsInfinity(a.Max) ? "at least " + F(a.Min) : double.IsInfinity(a.Min) ? "at most " + F(a.Max) : "between " + F(a.Min) + " and " + F(a.Max)) + ", not " + F(d) + ".");
                    return JsonValue.Num(d);
                case Kind.Flag:
                    if (v.Type == JsonValue.JsonType.Bool) return v;
                    string s = v.AsString("").Trim().ToLowerInvariant();
                    if (s == "true" || s == "yes" || s == "1") return JsonValue.Bool(true);
                    if (s == "false" || s == "no" || s == "0") return JsonValue.Bool(false);
                    throw new Problem(a.Name + " must be true or false.");
                case Kind.Choice:
                    string c = Plain(v.AsString("")), hit = a.Choices.FirstOrDefault(x => Plain(x) == c); double is1, is2; if (hit == null && double.TryParse(v.AsString("").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out is1)) hit = a.Choices.FirstOrDefault(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out is2) && Math.Abs(is1 - is2) < 1e-9);   // 2 for "2.0"
                    if (hit == null && c.Length > 3 && !c.StartsWith("no"))   // "load_panels" for panels: when it can only mean one of them ("not linear" cannot be read so)
                    {
                        List<string> fit = a.Choices.Where(x => c.Contains(Plain(x)) || Plain(x).Contains(c)).ToList(); if (fit.Count == 1) hit = fit[0];
                    }
                    if (hit == null) throw new Problem("\"" + v.AsString("") + "\" is not a value of " + a.Name + "." + Suggest(c, a.Choices) + " Values: " + string.Join(", ", a.Choices) + ".");
                    return JsonValue.Str(hit);
                case Kind.Text: case Kind.File:
                    if (v.Type == JsonValue.JsonType.Array || v.Type == JsonValue.JsonType.Object) throw new Problem(a.Name + " must be text.");
                    return JsonValue.Str(v.AsString(""));
                default: return v;
            }
        }
        internal static string F(double d) { return d.ToString("0.######", CultureInfo.InvariantCulture); }

        /// <summary>The call as it may run: a known tool, checked arguments, allowed in this mode. Needs no AxisVM.</summary>
        public static Dictionary<string, JsonValue> Allow(Tool t, JsonValue args)
        {
            Dictionary<string, JsonValue> given = Check(t, args); JsonValue dry;
            if (t.Writes && ReadOnly && !(given.TryGetValue("dry_run", out dry) && dry.BoolValue)) throw new Problem(t.Name + " changes the model and this server is read-only (NEXTRA_MODE=ask)." + (t.Args.Any(a => a.Name == "dry_run") ? " With dry_run: true it says what it would do." : ""));
            return given;
        }

        public static string Run(Tool t, Dictionary<string, JsonValue> given, Func<IAxisVMApplication> app)
        {
            Call c = new Call(t, given, app); t.Run(c);
            return c.Text();
        }

        // ---- finding a tool

        public static string Search(string words)
        {
            string[] w = (words ?? "").ToLowerInvariant().Split(new[] { ' ', ',', '.', '?', '_', '-', '/' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x.Length > 1 && !Small.Contains(x)).ToArray();
            var hits = All.Select(t => new { Tool = t, Score = w.Sum(x => Score(t, x)) }).Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(5).ToList();
            if (w.Length == 0 || hits.Count == 0) return (w.Length == 0 ? "" : "Nothing fits \"" + words + "\". ") + "All tools:\n" + List();
            return string.Join("\n", hits.Select(h => h.Tool.Name + "(" + Signature(h.Tool) + ")\n    " + h.Tool.Line)) + "\n" + HelpOn(hits[0].Tool.Name) + " shows arguments and examples.";
        }
        private static readonly HashSet<string> Small = new HashSet<string> { "the", "of", "to", "in", "on", "for", "and", "or", "with", "an", "is", "are", "all", "my", "how", "do", "what", "from", "model", "axisvm" };
        private static int Score(Tool t, string w)
        {
            if (w.Length > 4 && w.EndsWith("s")) w = w.Substring(0, w.Length - 1);
            int s = 0;
            if (t.Name.Contains(w)) s += 6;
            if (t.Words.ToLowerInvariant().Contains(w)) s += 4;
            if (t.Line.ToLowerInvariant().Contains(w)) s += 3;
            if (t.Args.Any(a => a.Name.Contains(w) || (a.Choices != null && a.Choices.Any(x => x.ToLowerInvariant().Contains(w))))) s += 2;
            if (s == 0 && t.Args.Any(a => a.Line.ToLowerInvariant().Contains(w))) s += 1;
            return s;
        }
        public static string List() { return string.Join("\n", All.Select(t => t.Name + (t.Writes ? " (writes)" : "") + ": " + t.Line)); }
        public static string Signature(Tool t) { return string.Join(", ", t.Args.Select(a => a.Name + (a.Required ? "" : "?"))); }

        public static string Help(string name)
        {
            Tool t = Find(name); StringBuilder b = new StringBuilder();
            b.Append(t.Name).Append(": ").Append(t.Line).Append(t.Writes ? " It changes something; undo takes back changes to the model." : "").Append('\n');
            foreach (Arg a in t.Args)
                b.Append("  ").Append(a.Name).Append(a.Required ? " (needed)" : "").Append(": ").Append(a.Line).Append(a.Choices != null ? " Values: " + string.Join(", ", a.Choices) + "." : "").Append(a.Default.Length > 0 ? " Default: " + a.Default + "." : "").Append('\n');
            foreach (string n in t.Notes) b.Append("Note: ").Append(n).Append('\n');
            foreach (Example e in t.Examples) b.Append(e.Line).Append(":\n  ").Append(Written(t, e.Args)).Append('\n');
            return b.ToString().TrimEnd();
        }

        public static JsonValue Schema(Tool t)
        {
            JsonValue p = JsonValue.Obj(), need = JsonValue.Arr();
            foreach (Arg a in t.Args) { p.Set(a.Name, a.Schema()); if (a.Required) need.Add(JsonValue.Str(a.Name)); }
            JsonValue s = JsonValue.Obj().Set("type", JsonValue.Str("object")).Set("properties", p);
            if (need.Count > 0) s.Set("required", need);
            return s.Set("additionalProperties", JsonValue.Bool(false));
        }
    }

    /// <summary>One call: its arguments, the model it works on and the answer it writes.</summary>
    public sealed class Call
    {
        private readonly Dictionary<string, JsonValue> given; private readonly StringBuilder text = new StringBuilder();
        private readonly Tool tool; private readonly Func<IAxisVMApplication> connect; private IAxisVMApplication app;

        internal Call(Tool tool, Dictionary<string, JsonValue> given, Func<IAxisVMApplication> connect) { this.tool = tool; this.given = given; this.connect = connect; }

        public IAxisVMApplication App { get { return app ?? (app = connect()); } }
        public IAxisVMModel Model
        {
            get { IAxisVMModel m = App.Models.Count > 0 ? App.Models.Item[1] : null; if (m == null) throw new Problem("AxisVM has no model open."); return m; }
        }

        public bool Has(string name) { return given.ContainsKey(name); }
        private JsonValue Get(string name) { JsonValue v; return given.TryGetValue(name, out v) ? v : null; }
        private string DefaultOf(string name) { Arg a = tool.Args.FirstOrDefault(x => x.Name == name); return a == null ? "" : a.Default; }
        public string Str(string name) { JsonValue v = Get(name); return v == null ? DefaultOf(name) : v.AsString(""); }
        public double Num(string name) { JsonValue v = Get(name); return v != null ? v.NumberValue : double.Parse(DefaultOf(name), CultureInfo.InvariantCulture); }
        public double? Maybe(string name) { JsonValue v = Get(name); return v == null ? (double?)null : v.NumberValue; }
        public int Whole(string name) { return (int)Math.Round(Num(name)); }
        public bool Flag(string name) { JsonValue v = Get(name); return v == null ? DefaultOf(name) == "true" : v.BoolValue; }
        public List<string> Texts(string name)
        {
            JsonValue v = Get(name); if (v == null) return new List<string>();
            return v.Type == JsonValue.JsonType.Array ? v.ArrayValue.Select(x => x.AsString("")).ToList() : v.AsString("").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }
        public List<double> Numbers(string name)
        {
            return Texts(name).Select(x => { double d; if (!double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new Problem(name + ": \"" + x + "\" is not a number."); return d; }).ToList();
        }

        /// <summary>Writes the report when the call asks for one. Without the argument nothing happens.</summary>
        internal void Report(Func<bool, Nextra.Report.ReportPaper> make)
        {
            if (!Has("report")) { if (Has("report_all")) throw new Problem("report_all needs report: the file to write."); return; }
            string file = ReportFile(), remark, made = make(Has("report_all") && Flag("report_all")).Save(file, out remark); Say("Report written: " + made + "." + (remark.Length > 0 ? " " + remark : ""));
        }
        /// <summary>The file of the report, checked. Call it before a long calculation, so that a wrong name does not waste it.</summary>
        internal string ReportFile()
        {
            if (!Has("report")) return null; string file = File("report", true), end = System.IO.Path.GetExtension(file).ToLowerInvariant(); if (end != ".pdf" && end != ".tex" && end != ".html") throw new Problem("report must end in .pdf, .tex or .html."); if (System.IO.File.Exists(file)) throw new Problem("There is already a file " + file + ". Give another name."); return file;
        }

        /// <summary>Puts the percents of mass_loads on the load cases; the cases that are not named do not count. False: the argument was not given.</summary>
        internal bool Shares(string name, List<SlsLoadCase> cases)
        {
            if (!Has(name)) return false; Dictionary<SlsLoadCase, double> want = new Dictionary<SlsLoadCase, double>();
            foreach (string text in Texts(name))
            {
                SlsLoadCase c = cases.FirstOrDefault(x => string.Equals(x.Name, text.Trim(), StringComparison.OrdinalIgnoreCase)); double share = double.NaN;
                if (c == null) { int at = text.LastIndexOfAny(new[] { ':', '=' }); if (at > 0 && double.TryParse(text.Substring(at + 1).Replace("%", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out share)) c = cases.FirstOrDefault(x => string.Equals(x.Name, text.Substring(0, at).Trim(), StringComparison.OrdinalIgnoreCase)); }
                if (c == null) throw new Problem("\"" + text + "\" is no load case with a percent. The model has: " + string.Join(", ", cases.Select(x => x.Name)) + ". Write for example \"" + cases.Select(x => x.Name).FirstOrDefault() + ": 100\"."); if (share < 0 || share > 100) throw new Problem("The percent of " + c.Name + " must be from 0 to 100."); want[c] = double.IsNaN(share) ? MassShare.Ticked(c) : share;
            }
            foreach (SlsLoadCase c in cases) { double x; c.Mass = want.TryGetValue(c, out x) ? x : 0; } return true;
        }

        /// <summary>A file name that must be a whole path; made ready to write to when <paramref name="write"/>.</summary>
        public string File(string name, bool write = false)
        {
            string p = Str(name).Trim().Trim('"'); if (p.Length == 0) return "";
            if (!System.IO.Path.IsPathRooted(p)) throw new Problem(name + " must be a whole path such as C:\\Projects\\Hall.axlink.json, not \"" + p + "\".");
            if (!write && !System.IO.File.Exists(p)) throw new Problem("There is no file " + p + ".");
            if (write && !System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(p))) throw new Problem("There is no folder " + System.IO.Path.GetDirectoryName(p) + ".");
            return p;
        }

        /// <summary>The numbers AxisVM shows. The default is the selection in AxisVM; nothing selected is a Problem unless <paramref name="empty"/>.</summary>
        public List<int> Ids(string name, bool empty = false)
        {
            string of = tool.Args.First(a => a.Name == name).Of; JsonValue v = Get(name); int count = Model3.Count(Model, of);
            string s = v == null ? DefaultOf(name) : v.Type == JsonValue.JsonType.Array ? string.Join(",", v.ArrayValue.Select(x => x.AsString(""))) : v.AsString("");
            s = s.Trim().ToLowerInvariant(); List<int> ids;
            if (s == "all") return Enumerable.Range(1, count).ToList();
            if (s == "none" || s.Length == 0) ids = new List<int>();
            else if (s.StartsWith("select"))
            {
                ids = Model3.Selected(Model, of);
                if (ids.Count == 0 && !empty) throw new Problem("Nothing is selected in AxisVM. Give " + name + " as numbers (the tool \"find\" lists them), or ask the person to select the " + of + ".");
            }
            else
            {
                ids = new List<int>();
                foreach (string part in s.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] ends = part.Split('-'); int a, b;
                    if (ends.Length > 2 || !Id(ends[0], out a) || !Id(ends[ends.Length - 1], out b)) throw new Problem(name + ": \"" + part + "\" is not a number. Use [1,2,5], \"1-4, 8\", \"all\" or \"selected\".");
                    for (int i = Math.Min(a, b); i <= Math.Max(a, b) && ids.Count <= count + 1; i++) if (!ids.Contains(i)) ids.Add(i);
                }
            }
            List<int> wrong = ids.Where(i => i < 1 || i > count).ToList();
            if (wrong.Count > 0) throw new Problem((of == "supports" ? "Nodal support " : char.ToUpperInvariant(of[0]) + of.Substring(1, of.Length - 2) + " ") + wrong[0] + " does not exist: the model has " + (count == 0 ? "no " + of : count + " " + of + " (1 to " + count + ")") + ". The tool \"find\" lists them.");
            if (ids.Count == 0 && !empty) throw new Problem(name + " is empty.");
            return ids;
        }
        private static bool Id(string s, out int id) { return int.TryParse(s.TrimStart('l', 'n', 'd', 'm', 'p', 's', '#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out id); }

        // ---- the answer
        public void Say(string line) { text.Append(line).Append('\n'); }
        public void Notes(IEnumerable<string> notes) { foreach (string n in notes) Say("Note: " + n); }

        /// <summary>Rows with | between the cells; the rows over the limit are counted, not left out silently.</summary>
        public void Table(string[] head, IEnumerable<string[]> rows, int limit, string more = "raise limit to see them")
        {
            Say(string.Join(" | ", head)); int n = 0;
            foreach (string[] r in rows) if (++n <= limit) Say(string.Join(" | ", r));
            if (n == 0) Say("(none)"); else if (n > limit) Say("... " + (n - limit) + " more rows: " + more + ".");
        }
        public string Text() { return text.ToString().TrimEnd(); }
        public static string F(double v) { return double.IsNaN(v) ? "-" : v == 0 ? "0" : Math.Abs(v) >= 1000 ? v.ToString("0.#", CultureInfo.InvariantCulture) : Math.Abs(v) >= 0.001 ? v.ToString("0.###", CultureInfo.InvariantCulture) : v.ToString("0.##E+0", CultureInfo.InvariantCulture); }
        /// <summary>A force or moment in kN or kNm: what is left over from adding up (less than 0.0005) is 0.</summary>
        public static string Force(double v) { return F(Math.Abs(v) < 0.0005 ? 0 : v); }
        public static string Count(int n, string one, string many) { return n + " " + (n == 1 ? one : many); }
    }
}
