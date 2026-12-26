using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AxisVM_plugin.Core;

namespace Nextra.Results
{
    /// <summary>
    /// The results file "name.axresults.json": what AxisVM gives to Rhino, Grasshopper and the assistant. It needs nothing
    /// else to be read: every element with its attributes, geometry (m) and Rhino ids, then one table per sort of result and
    /// load case. Values in kN, m, mm, N/mm² as the components say.
    /// </summary>
    public sealed class ResultFile : IResultSource
    {
        public const string Extension = ".axresults.json";
        private const int Version = 1;

        public string ModelName = "", Written = "", Program = "";
        private readonly List<ResultElement> model = new List<ResultElement>();
        public readonly List<ResultTable> Tables = new List<ResultTable>();

        public string Title
        {
            get
            {
                DateTime at;
                string when = DateTime.TryParse(Written, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) ? at.ToLocalTime().ToString("g") : Written;
                return ModelName + (when.Length > 0 ? ", read " + when : "");
            }
        }
        public List<ResultElement> Model { get { return model; } }
        private readonly List<PropertySet> properties = new List<PropertySet>();
        /// <summary>The sections and materials with all their values; empty in files written before toolbox 1.2.</summary>
        public List<PropertySet> Properties { get { return properties; } }
        public List<ResultCase> Cases { get { return Tables.Select(t => t.Case).Distinct().ToList(); } }
        public List<ResultKind> Kinds { get { return ResultKind.All.Where(k => Tables.Any(t => t.Kind == k && t.Rows.Count > 0)).ToList(); } }
        public ResultTable Table(ResultKind kind, ResultCase c)
        {
            return Tables.FirstOrDefault(t => t.Kind == kind && t.Case == c) ?? new ResultTable { Kind = kind, Case = c };
        }

        /// <summary>The results file that belongs to a link file or a model file: same folder, same name.</summary>
        public static string PathFor(string file)
        {
            string name = Path.GetFileName(file);
            foreach (string end in new[] { ".axlink.json", Extension, ".json", ".axs", ".3dm" })
                if (name.EndsWith(end, StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - end.Length); break; }
            return Path.Combine(Path.GetDirectoryName(file) ?? "", name + Extension);
        }

        // ------------------------------------------------------------------ writing

        /// <summary>Writes the chosen tables. The old file stays as it is until the new one is complete.</summary>
        public static int Write(string path, string modelName, string program, IEnumerable<ResultElement> geometry, IEnumerable<PropertySet> properties, IEnumerable<ResultTable> tables)
        {
            List<ResultTable> list = tables.Where(t => t.Rows.Count > 0 || t.Notes.Count > 0).ToList();
            Dictionary<ResultElement, int> index = new Dictionary<ResultElement, int>();
            List<ResultElement> elements = new List<ResultElement>();
            Action<ResultElement> add = e => { if (!index.ContainsKey(e)) { index[e] = elements.Count; elements.Add(e); } };
            foreach (ResultElement e in geometry) add(e);
            int shown = elements.Count, rows = 0;
            foreach (ResultTable t in list) foreach (ResultRow r in t.Rows) add(r.Element);

            string temp = path + ".saving";
            using (StreamWriter w = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                w.Write("{\"axresults\":" + Version + ",\"model\":" + S(modelName) + ",\"program\":" + S(program) + ",\"written\":" + S(DateTime.UtcNow.ToString("o")) +
                        ",\"units\":\"m; values as named per component\",\"shown\":" + shown + ",\n\"elements\":[");
                for (int i = 0; i < elements.Count; i++)
                {
                    ResultElement e = elements[i];
                    w.Write((i > 0 ? ",\n" : "\n") + "{\"what\":" + S(e.What) + ",\"id\":" + e.Id);
                    if (e.Domain > 0) w.Write(",\"domain\":" + e.Domain);
                    foreach (KeyValuePair<string, string> kv in new[] { P("type", e.Type), P("material", e.Material), P("section", e.Section), P("support", e.Support) })
                        if (!string.IsNullOrEmpty(kv.Value)) w.Write(",\"" + kv.Key + "\":" + S(kv.Value));
                    if (e.Thickness > 0) w.Write(",\"thickness\":" + N(e.Thickness));
                    if (e.Rhino.Count > 0) w.Write(",\"rhino\":[" + string.Join(",", e.Rhino.Select(S)) + "]");
                    if (e.Kdef > 0) w.Write(",\"kdef\":" + N(e.Kdef));
                    if (e.LocalZ != null) w.Write(",\"z\":" + X(e.LocalZ));
                    w.Write(",\"points\":[" + string.Join(",", e.Points.Select(X)) + "]}");
                }
                w.Write("],\n\"properties\":[" + string.Join(",", (properties ?? new PropertySet[0]).Select(p => "\n{\"what\":" + S(p.What) + ",\"name\":" + S(p.Name) + ",\"values\":[" +
                        string.Join(",", p.Items.Select(i => "[" + S(i.Key) + "," + S(i.Name) + "," + S(i.Unit) + "," + (i.IsText ? S(i.Text) : N(i.Value)) + "]")) + "]}")));
                w.Write("],\n\"tables\":[");
                for (int i = 0; i < list.Count; i++)
                {
                    ResultTable t = list[i]; ResultCase c = t.Case;
                    w.Write((i > 0 ? ",\n" : "\n") + "{\"kind\":" + S(t.Kind.Key) + ",\"name\":" + S(t.Kind.Name) + ",\"axes\":" + S(t.Kind.Axes) +
                            ",\"components\":[" + string.Join(",", t.Kind.Components.Select(k => S(k.Name))) + "],\"unitOf\":[" + string.Join(",", t.Kind.Components.Select(k => S(k.Unit))) + "]" +
                            ",\"case\":{\"id\":" + c.Id + ",\"name\":" + S(c.Name) + ",\"combination\":" + B(c.Combination) + ",\"group\":" + S(c.Group) + ",\"nonlinear\":" + B(c.Nonlinear) +
                            ",\"level\":" + c.Level + ",\"levels\":" + c.Levels + ",\"factor\":" + N(c.LoadFactor) + ",\"converged\":" + B(c.Converged) + "}" +
                            ",\"notes\":[" + string.Join(",", t.Notes.Select(S)) + "],\"rows\":[");
                    for (int k = 0; k < t.Rows.Count; k++)
                    {
                        ResultRow r = t.Rows[k]; rows++;
                        w.Write((k > 0 ? "," : "") + "\n[" + index[r.Element] + "," + S(r.At) + "," + (r.Point == null ? "null" : X(r.Point)) + "," + string.Join(",", r.Values.Select(N)) + "]");
                    }
                    w.Write("]}");
                }
                w.Write("]}\n");
            }
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            return rows;
        }

        private static KeyValuePair<string, string> P(string k, string v) { return new KeyValuePair<string, string>(k, v); }
        private static string B(bool b) { return b ? "true" : "false"; }
        private static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("G7", CultureInfo.InvariantCulture); }
        private static string X(double[] p) { return "[" + string.Join(",", p.Select(v => Math.Round(v, 6).ToString("R", CultureInfo.InvariantCulture))) + "]"; }
        private static string S(string s) { return JsonValue.Str(s ?? "").ToJson(); }

        // ------------------------------------------------------------------ reading

        /// <summary>Reads a results file. Throws with a sentence the user can act on.</summary>
        public static ResultFile Read(string path)
        {
            JsonValue root;
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(f, Encoding.UTF8)) root = JsonValue.Parse(r.ReadToEnd());
            JsonValue v = root["axresults"];
            if (v == null) throw new InvalidDataException("This is not a results file from AxisVM. Its name ends in " + Extension + ".");
            if (v.AsInt(0) > Version) throw new InvalidDataException("These results were written by a newer Nextra Toolbox. Update this one to read them.");

            ResultFile file = new ResultFile { ModelName = Text(root, "model"), Program = Text(root, "program"), Written = Text(root, "written") };
            List<ResultElement> elements = new List<ResultElement>();
            foreach (JsonValue j in root["elements"].ArrayValue)
            {
                ResultElement e = new ResultElement { What = Text(j, "what"), Id = j["id"].AsInt(0), Type = Text(j, "type"), Material = Text(j, "material"), Section = Text(j, "section"), Support = Text(j, "support") };
                if (j["domain"] != null) e.Domain = j["domain"].AsInt(0);
                if (j["thickness"] != null) e.Thickness = j["thickness"].AsDouble(0);
                if (j["rhino"] != null) foreach (JsonValue g in j["rhino"].ArrayValue) e.Rhino.Add(g.AsString(""));
                if (j["kdef"] != null) e.Kdef = j["kdef"].AsDouble(0);
                if (j["z"] != null) e.LocalZ = Point(j["z"]);
                foreach (JsonValue p in j["points"].ArrayValue) e.Points.Add(Point(p));
                elements.Add(e);
            }
            file.model.AddRange(elements.Take(root["shown"] == null ? 0 : root["shown"].AsInt(0)));

            if (root["properties"] != null) foreach (JsonValue j in root["properties"].ArrayValue)
            {
                PropertySet p = new PropertySet { What = Text(j, "what"), Name = Text(j, "name") };
                foreach (JsonValue i in j["values"].ArrayValue)
                    p.Items.Add(i.At(3).Type == JsonValue.JsonType.Number ? new PropertyValue(i.At(0).AsString(""), i.At(1).AsString(""), i.At(2).AsString(""), i.At(3).NumberValue) : new PropertyValue(i.At(0).AsString(""), i.At(1).AsString(""), i.At(3).AsString("")));
                file.properties.Add(p);
            }

            Dictionary<string, ResultCase> cases = new Dictionary<string, ResultCase>();
            foreach (JsonValue j in root["tables"].ArrayValue)
            {
                ResultKind kind = ResultKind.Find(Text(j, "kind"));
                if (kind == null) continue;
                JsonValue c = j["case"];
                string key = (c["combination"].BoolValue ? "c" : "l") + c["id"].AsInt(0) + (c["nonlinear"].BoolValue ? "n" : "");
                ResultCase rc;
                if (!cases.TryGetValue(key, out rc))
                    cases[key] = rc = new ResultCase
                    {
                        Id = c["id"].AsInt(0), Name = Text(c, "name"), Combination = c["combination"].BoolValue, Group = Text(c, "group"), Nonlinear = c["nonlinear"].BoolValue,
                        Level = c["level"].AsInt(0), Levels = c["levels"].AsInt(0), LoadFactor = Number(c["factor"]), Converged = c["converged"].BoolValue
                    };
                ResultTable t = new ResultTable { Kind = kind, Case = rc };
                foreach (JsonValue n in j["notes"].ArrayValue) t.Notes.Add(n.AsString(""));
                foreach (JsonValue r in j["rows"].ArrayValue)
                {
                    ResultRow row = new ResultRow { Element = elements[r.At(0).AsInt(0)], At = r.At(1).AsString(""), Point = r.At(2) == null || r.At(2).IsNull ? null : Point(r.At(2)), Values = new double[kind.Components.Length] };
                    for (int i = 0; i < row.Values.Length; i++) row.Values[i] = i + 3 < r.Count ? Number(r.At(i + 3)) : double.NaN;
                    t.Rows.Add(row);
                }
                file.Tables.Add(t);
            }
            return file;
        }

        private static string Text(JsonValue j, string key) { return j[key] == null ? "" : j[key].AsString(""); }
        private static double Number(JsonValue v) { return v == null || v.Type != JsonValue.JsonType.Number ? double.NaN : v.NumberValue; }
        private static double[] Point(JsonValue p) { return new[] { p.At(0).AsDouble(0), p.At(1).AsDouble(0), p.At(2).AsDouble(0) }; }
    }
}
