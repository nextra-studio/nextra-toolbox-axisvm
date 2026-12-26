using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AxisBridge.Attributes;
using AxisBridge.Export;
using AxisBridge.Library;
using AxisBridge.Link;
using AxisBridge.Loads;
using AxisBridge.Results;
using AxisVM_plugin.Core;
using Newtonsoft.Json.Linq;
using Nextra.Results;
using Rhino;
using Rhino.DocObjects;
using AxKeys = AxisBridge.Attributes.AxKeys;

namespace AxisBridge.Api
{
    /// <summary>What is wrong and what to do about it, in a sentence for the caller.</summary>
    public sealed class AxApiException : Exception { public AxApiException(string message) : base(message) { } }

    /// <summary>
    /// The plug-in without windows, for scripts and assistants: AxApi.Call("tag", "{...json...}") gives text back. A new call is
    /// one new entry in <see cref="Calls"/>; its help, the check of its arguments and the list of calls follow from it.
    /// </summary>
    public static class AxApi
    {
        private sealed class Entry
        {
            public string Name, Line, Help; public string[] Args; public Func<RhinoDoc, JObject, string> Run;
            public Entry(string name, string line, string args, string help, Func<RhinoDoc, JObject, string> run) { Name = name; Line = line; Args = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); Help = help; Run = run; }
        }

        private const string Which = "Which objects: ids [\"...\"] (Rhino object ids), or select \"selected\" | \"tagged\" | a layer (\"Beams\") | a type such as \"Beam\". ";

        private static readonly Entry[] Calls =
        {
            new Entry("status", "The Rhino file: units, tagged elements by type, link file, results file, names in the library.", "", "No arguments.", Status),
            new Entry("help", "The calls, one call, or the attributes of an element type.", "about", "about: a call (tag), a type (Beam, Shell, OneWayLoadPanel, Point ...) or an attribute (Release). Left out: all calls.", Help),
            new Entry("read", "List objects with their attributes.", "ids select limit", Which + "limit: objects shown (40). Without ids or select: tagged.", ReadObjects),
            new Entry("tag", "Give objects structural attributes and loads. Everything is checked first; one Undo takes it back.", "ids select set loads add_loads dry_run",
                Which + "set {\"Type\": \"Beam\", \"Section\": \"IPE300\", \"Material\": \"S355\", \"Release\": \"pin\"}: attributes without the Ax_ in front; \"\" removes one. loads [{\"case\": \"Live\", \"q\": [0,0,-5]}]: " +
                "q = line load on a curve (kN/m) or area load on a surface (kN/m2), with q2, from, to (0 to 1) for a part or a slope; force [Fx,Fy,Fz,Mx,My,Mz] = point load in kN and kNm, with at (0 to 1 on a curve, [x,y,z] on a surface). " +
                "system: Global (default), Local, Projected (surfaces). loads replaces the loads there are; add_loads: true keeps them. dry_run: true only checks.", Tag),
            new Entry("clear", "Take the structural attributes off objects.", "ids select", Which, Clear),
            new Entry("library", "Read or add materials, sections, load cases and combinations of this file.", "materials sections load_cases combinations",
                "materials [\"S355\"], sections [\"IPE300\", \"200x400\"] (width x height in mm), load_cases [\"Wind X\"], combinations [{\"name\": \"ULS 1\", \"type\": \"ULS\", \"terms\": {\"Dead\": 1.35, \"Live\": 1.5}}]. Without arguments: what there is. What is there already stays.", Library),
            new Entry("catalog", "Find the exact name of a material or section in AxisVM's catalogue.", "words limit", "words: a part of the name, spaces do not matter (hea300). limit: rows (20).", Catalog),
            new Entry("check", "Build the model without writing it and say what is wrong or doubtful.", "", "No arguments. Do this before send.", Check),
            new Entry("send", "Write the tagged model to the link file for AxisVM (as AxLink, Send to AxisVM).", "file", "file: a path ending in .axlink.json; left out: the one this Rhino file used last. Then load it in AxisVM with the toolbox tool rhino_load.", Send),
            new Entry("load", "Take over what was changed in AxisVM (as AxLink, Load from AxisVM). One Undo takes it back.", "file delete", "First run the toolbox tool rhino_send in AxisVM. delete: true also deletes here what was deleted in AxisVM.", LoadBack),
            new Entry("result_attributes", "Write results and properties (section, material, EA, EI, GA) on the Rhino objects as attributes AxRes_... and AxProp_....", "file kinds cases values each_case properties remove ids select",
                "First run the toolbox tool results_to_rhino in AxisVM. Writes per object the largest and smallest value over the cases, and where it comes from. kinds [\"line_forces\"], cases [\"ULS 1\"], values [\"My\", \"Vz\"]: only these; left out: all. each_case: true also writes every case by itself. properties: false leaves the properties out. remove: true takes them off again. " + Which + "Left out: all objects in the results. One Undo takes it back.", WriteResults),
            new Entry("results", "Read the results AxisVM wrote for this file, by Rhino object.", "file kind case value ids select limit show",
                "First run the toolbox tool results_to_rhino in AxisVM. Without kind: which kinds and cases there are. case: a name, or max / min over all cases (default: max and min, largest size first). value: a component such as My or eZ. " + Which + "limit: rows (30). show: true opens the results window for the person.", ReadResults),
        };

        /// <summary>The names of the calls, for the checks and the help.</summary>
        public static string[] Names { get { return Calls.Select(c => c.Name).ToArray(); } }

        public static string Call(string name, string json)
        {
            try
            {
                RhinoDoc doc = RhinoDoc.ActiveDoc; if (doc == null) throw new AxApiException("No Rhino file is open.");
                Entry e = Calls.FirstOrDefault(c => c.Name == (name ?? "").Trim().ToLowerInvariant());
                if (e == null) throw new AxApiException("There is no call \"" + name + "\". Use " + string.Join(", ", Names) + ".");
                JObject a; try { a = string.IsNullOrWhiteSpace(json) ? new JObject() : JObject.Parse(json); } catch (Exception ex) { throw new AxApiException("The arguments are not JSON: " + ex.Message); }
                foreach (JProperty p in a.Properties()) if (!e.Args.Contains(p.Name))
                    throw new AxApiException(e.Name + " has no \"" + p.Name + "\". " + (e.Args.Length == 0 ? "It takes no arguments." : "Use " + string.Join(", ", e.Args) + ". " + e.Help));
                return e.Run(doc, a);
            }
            catch (AxApiException ex) { return "ERROR " + ex.Message; }
            catch (Exception ex) { return "ERROR " + ex.GetType().Name + ": " + ex.Message; }
        }

        // ------------------------------------------------------------------ help

        // attribute, what it is, example, does it parse as the AxisVM importer parses it
        private delegate bool Parser(string v, AxUnits u, out string why);
        private sealed class Key { public string Name, Line, Example; public Parser Ok; public Key(string name, string line, string example, Parser ok = null) { Name = name; Line = line; Example = example; Ok = ok; } }

        private static readonly Key[] Keys =
        {
            new Key("Type", "Curves: " + string.Join(", ", AxSchema.LineTypes) + ". Points: Simple (a plain node).", "Beam"),
            new Key("FEType", "Surfaces: " + string.Join(", ", AxSchema.SurfaceTypes) + ".", "Shell"),
            new Key("Material", "Name in the AxisVM catalogue (call catalog).", "S355"),
            new Key("Section", "A profile name, or width x height in mm; two names for a tapered member.", "IPE300   300x500   HEA200; HEA300"),
            new Key("Thickness", "In the units of this Rhino file.", "200", (string v, AxUnits u, out string w) => { double[] r; if (!AttributeParser.TryParseNumbers(v, 1, out r, out w)) return false; if (r[0] <= 0) { w = "it must be more than 0"; return false; } return true; }),
            new Key("Support", "fixed, pinned, roller-z, or six stiffnesses kx,ky,kz,kxx,kyy,kzz (kN/m, kNm/rad; 1E10 = rigid, 0 = free; per metre on a curve).", "pinned   0,0,1E10,0,0,0", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseSupport(v, u, false, out r, out w); }),
            new Key("SurfaceSupport", "Elastic foundation in kN/m/m2: kz, or kx,ky,kz.", "20000", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseSurfaceSupport(v, u, out r, out w); }),
            new Key("Release", "fix, pin, semi-pin, or per end six values kx,ky,kz,kxx,kyy,kzz (0 = free, 1E10 = rigid).", "pin   start=1E10,1E10,1E10,1E10,0,1E10; end=1E10,1E10,1E10,1E10,1E10,1E10", (string v, AxUnits u, out string w) => { ReleaseSpec r; return AttributeParser.TryParseRelease(v, u, out r, out w); }),
            new Key("LocalAxis", "Direction of local z on a member, of local x on a surface.", "0,0,1", (string v, AxUnits u, out string w) => { RhinoXyz r; return AttributeParser.TryParseDirection(v, out r, out w); }),
            new Key("Eccentricity", "Offset of the axis in the units of this file: x,y,z or start=...; end=...", "0,0,-150", (string v, AxUnits u, out string w) => { RhinoXyz a, b; return AttributeParser.TryParseEccentricity(v, u, out a, out b, out w); }),
            new Key("Stiffness", "Spring, edge hinge, line link: kx,ky,kz,kxx,kyy,kzz (kN/m, kNm/rad; per metre along an edge).", "1E10,1E10,1E10,0,0,0", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseStiffness(v, u, out r, out w); }),
            new Key("CoupledDOF", "Node link: six flags, 1 = coupled, 0 = free.", "1,1,1,0,0,0", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseCoupledDofs(v, u, out r, out w); }),
            new Key("HingeDomains", "Edge hinge: ids of the surfaces it releases, with ; between. Without: every surface along it.", "<id>;<id>"),
            new Key("LineLink", "On the slave curve: the id of the master curve.", "<id>"),
            new Key("SpanDirection", "One-way panel: auto (shorter span), autolong, x, y, z or a direction.", "auto"),
            new Key("EdgeSpacing", "One-way panel: strips of this width along the edges, in the units of this file.", "500", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseNumbers(v, 1, out r, out w); }),
            new Key("SpanTolerance", "One-way panel: degrees a receiving member may be off square.", "10", (string v, AxUnits u, out string w) => { double[] r; return AttributeParser.TryParseNumbers(v, 1, out r, out w); }),
            new Key("LoadTargets", "Two-way panel: ids of the only curves and points that receive its load.", "<id>;<id>"),
            new Key("Parts", "Part names, with ; between.", "Roof;Frame A"),
            new Key("Diaphragm", "Name of a rigid diaphragm; equal names are one.", "Floor 1"),
        };
        private static readonly string[] LoadKeys = { AxKeys.NodalLoad, AxKeys.PointLoad, AxKeys.DistLoad };

        private static string Help(RhinoDoc doc, JObject a)
        {
            string about = Str(a, "about").Trim(); if (about.StartsWith("Ax_", StringComparison.OrdinalIgnoreCase)) about = about.Substring(3);
            if (about.Length == 0) return "Calls:\n" + string.Join("\n", Calls.Select(c => "  " + c.Name + (c.Args.Length > 0 ? " {" + string.Join(", ", c.Args) + "}" : "") + ": " + c.Line)) + "\nMore: help {\"about\": \"tag\"}, help {\"about\": \"Beam\"}. Types: Point, " + string.Join(", ", AxSchema.LineTypes.Concat(AxSchema.SurfaceTypes)) + ".";
            Entry e = Calls.FirstOrDefault(c => string.Equals(c.Name, about, StringComparison.OrdinalIgnoreCase)); if (e != null) return e.Name + ": " + e.Line + "\n" + e.Help;
            Func<string, bool> fits = null; string line = AxSchema.NormalizeLineType(about), face = AxSchema.NormalizeSurfaceType(about);
            if (string.Equals(about, "Point", StringComparison.OrdinalIgnoreCase) || string.Equals(about, "Node", StringComparison.OrdinalIgnoreCase)) { fits = AxSchema.PointKeyApplies; about = "A point"; }
            else if (line != null) { fits = k => AxSchema.LineKeyApplies(line, k); about = line; } else if (face != null) { fits = k => AxSchema.SurfaceKeyApplies(face, k); about = face; }
            if (fits != null) return about + " can have:\n" + string.Join("\n", Keys.Where(k => fits("Ax_" + k.Name)).Select(Say)) + "\n  loads: " + (LoadKeys.Any(fits) ? "yes, see help {\"about\": \"tag\"}" : "none");
            Key one = Keys.FirstOrDefault(k => string.Equals(k.Name, about, StringComparison.OrdinalIgnoreCase)); if (one != null) return Say(one);
            throw new AxApiException("Nothing is called \"" + about + "\". Calls: " + string.Join(", ", Names) + ". Attributes: " + string.Join(", ", Keys.Select(k => k.Name)) + ".");
        }
        private static string Say(Key k) { return "  " + k.Name + ": " + k.Line + " Example: " + k.Example; }

        // ------------------------------------------------------------------ objects

        private static string Str(JObject a, string key) { JToken t = a[key]; return t == null || t.Type == JTokenType.Null ? "" : t.Type == JTokenType.Float || t.Type == JTokenType.Integer ? ((double)t).ToString("R", CultureInfo.InvariantCulture) : t.ToString(); }
        private static bool Yes(JObject a, string key) { JToken t = a[key]; return t != null && (t.Type == JTokenType.Boolean ? (bool)t : string.Equals(t.ToString(), "true", StringComparison.OrdinalIgnoreCase)); }
        private static int Whole(JObject a, string key, int def) { int n; return int.TryParse(Str(a, key), out n) && n > 0 ? n : def; }
        private static List<string> Texts(JObject a, string key)
        {
            JToken t = a[key]; if (t == null || t.Type == JTokenType.Null) return new List<string>();
            return (t is JArray ? t.Select(x => x.ToString()) : t.ToString().Split(',', ';')).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }
        private static string F(double v) { return v.ToString("G6", CultureInfo.InvariantCulture); }
        private static string Count(int n, string one) { return n + " " + one + (n == 1 ? "" : "s"); }

        private static List<RhinoObject> All(RhinoDoc doc) { return doc.Objects.FindByFilter(new ObjectEnumeratorSettings { NormalObjects = true, LockedObjects = true, HiddenObjects = true }).Where(o => o != null && o.Geometry != null && !(o.Geometry is Rhino.Geometry.TextDot)).ToList(); }
        private static bool Tagged(RhinoObject o) { return AxClassify.IsTagged(AttrReader.GetAxAttributes(o)); }
        private static AxGeomKind KindOf(RhinoObject o) { return AxClassify.KindOf(o, AttrReader.GetAxAttributes(o)); }
        private static string TypeOf(RhinoObject o) { return AxClassify.ElementTypeName(o, AttrReader.GetAxAttributes(o)); }

        private static List<RhinoObject> Objects(RhinoDoc doc, JObject a, string without)
        {
            List<string> ids = Texts(a, "ids"); string select = Str(a, "select").Trim();
            if (ids.Count > 0 && select.Length > 0) throw new AxApiException("Give ids or select, not both.");
            List<RhinoObject> found = new List<RhinoObject>();
            if (ids.Count > 0)
            {
                foreach (string s in ids)
                {
                    Guid g; RhinoObject o = Guid.TryParse(s, out g) ? doc.Objects.FindId(g) : null;
                    if (o == null || o.IsDeleted) throw new AxApiException("There is no object with the id " + s + (Guid.TryParse(s, out g) ? "." : "; an id looks like 3f2a...-....-....; a handle of another program is not one."));
                    if (!found.Contains(o)) found.Add(o);
                }
                return found;
            }
            if (select.Length == 0) select = without; if (select.Length == 0) throw new AxApiException("Say which objects: " + Which);
            bool named = select.StartsWith("layer", StringComparison.OrdinalIgnoreCase) && select.Length > 6 && " :=".IndexOf(select[5]) >= 0 && doc.Layers.FindByFullPath(select, RhinoMath.UnsetIntIndex) < 0; if (named) select = select.Substring(5).TrimStart(' ', ':', '=').Trim('"', ' ');   // "layer Beams", "layer:Beams"
            if (!named && select == "selected") { found = doc.Objects.GetSelectedObjects(false, false).ToList(); if (found.Count == 0) throw new AxApiException("Nothing is selected in Rhino."); return found; }
            List<RhinoObject> all = All(doc);
            if (!named && (select == "tagged" || select == "all")) return all.Where(Tagged).ToList();
            int layer = doc.Layers.FindByFullPath(select, RhinoMath.UnsetIntIndex);
            if (layer >= 0) { string path = doc.Layers[layer].FullPath; found = all.Where(o => { string p = doc.Layers[o.Attributes.LayerIndex].FullPath; return p == path || p.StartsWith(path + "::", StringComparison.Ordinal); }).ToList(); }
            else
            {
                string type = AxSchema.NormalizeLineType(select) ?? AxSchema.NormalizeSurfaceType(select) ?? (string.Equals(select, "Point", StringComparison.OrdinalIgnoreCase) || string.Equals(select, "Node", StringComparison.OrdinalIgnoreCase) ? "Node" : null);
                if (type == null) throw new AxApiException("select \"" + select + "\" is not selected, tagged, a layer or a type. Layers: " + string.Join(", ", doc.Layers.Where(l => !l.IsDeleted).Take(20).Select(l => l.FullPath)) + ".");
                found = all.Where(o => Tagged(o) && TypeOf(o) == type).ToList();
            }
            if (found.Count == 0) throw new AxApiException("There is nothing in \"" + select + "\"."); return found;
        }

        private static string Line(RhinoObject o)
        {
            Dictionary<string, string> at = AttrReader.GetAxAttributes(o); at.Remove(AxKeys.Guid);
            string name = string.IsNullOrEmpty(o.Attributes.Name) ? "" : " \"" + o.Attributes.Name + "\"";
            return o.Id + name + " | " + (at.Count == 0 ? o.ObjectType + ", no attributes" : string.Join(" | ", at.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key.Substring(3) + "=" + k.Value)));
        }

        // ------------------------------------------------------------------ calls

        private static string Status(RhinoDoc doc, JObject a)
        {
            StringBuilder s = new StringBuilder(); List<RhinoObject> all = All(doc), tagged = all.Where(Tagged).ToList(); AxLibrary lib = AxLibrary.Load(doc);
            s.AppendLine("File: " + (string.IsNullOrEmpty(doc.Path) ? "not saved yet" : doc.Path) + ". Units: " + doc.ModelUnitSystem + ". Loads are always in kN, kNm, kN/m, kN/m2; sections in mm.");
            s.AppendLine("Tagged: " + (tagged.Count == 0 ? "nothing yet" : string.Join(", ", tagged.GroupBy(TypeOf).OrderBy(g => g.Key).Select(g => g.Count() + " " + g.Key))) + ". Untagged curves, surfaces and points: " + all.Count(o => !Tagged(o) && KindOf(o) != AxGeomKind.Other) + ".");
            string link = AxLinkSync.LinkPath(doc);
            if (link.Length == 0) s.AppendLine("Link file: none yet. send makes one.");
            else
            {
                AxLinkSync.LinkStatus l = AxLinkSync.Status(doc, link);
                s.AppendLine("Link file: " + link + (l.RhinoSent.Length > 0 ? "; sent from Rhino " + AxLinkSync.Local(l.RhinoSent) + (l.RhinoPending ? ", not loaded in AxisVM yet" : ", loaded in AxisVM") : "; not sent yet") + (l.AxisVmNew ? "; AxisVM has " + Count(l.AxisVmChanges, "change") + " to load" : "") + ".");
            }
            string res = ResultsWindow.Find(doc); s.AppendLine("Results: " + (res.Length == 0 ? "none yet. Use the toolbox tool results_to_rhino in AxisVM." : res + ", written " + File.GetLastWriteTime(res).ToString("yyyy-MM-dd HH:mm") + "."));
            s.Append("Library: materials " + string.Join(", ", lib.MaterialNames()) + "; sections " + string.Join(", ", lib.SectionNames()) + "; load cases " + string.Join(", ", lib.LoadCaseNames()) + "; combinations " + (lib.Combinations.Count == 0 ? "none" : string.Join(", ", lib.Combinations.Select(c => c.Name))) + ".");
            return s.ToString();
        }

        private static string ReadObjects(RhinoDoc doc, JObject a)
        {
            List<RhinoObject> o = Objects(doc, a, "tagged"); int limit = Whole(a, "limit", 40);
            return Count(o.Count, "object") + (o.Count > limit ? ", the first " + limit : "") + ":\n" + string.Join("\n", o.Take(limit).Select(Line));
        }

        private static string Tag(RhinoDoc doc, JObject a)
        {
            List<RhinoObject> objects = Objects(doc, a, ""); JObject set = a["set"] as JObject; JArray loads = a["loads"] as JArray;
            if (a["set"] != null && set == null) throw new AxApiException("set must be an object, such as {\"Section\": \"IPE300\"}."); if (a["loads"] != null && loads == null) throw new AxApiException("loads must be a list, such as [{\"case\": \"Live\", \"q\": [0,0,-5]}].");
            if (set == null && loads == null) throw new AxApiException("Nothing to do: give set, loads or both.");
            AxUnits units = new AxUnits { LengthToM = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Meters) }; List<string> notes = new List<string>();
            AxLibrary lib = AxLibrary.Load(doc); AxCatalog catalog = null; bool looked = false; List<string> added = new List<string>();
            var todo = new List<KeyValuePair<RhinoObject, KeyValuePair<AttrEdit, AxGeomKind>>>();

            foreach (IGrouping<AxGeomKind, RhinoObject> g in objects.GroupBy(o => KindOf(o)))
            {
                if (g.Key == AxGeomKind.Other) throw new AxApiException(Count(g.Count(), "object") + " (" + g.First().ObjectType + ", " + g.First().Id + ") cannot be an element. Only points, curves, surfaces, polysurfaces and meshes can.");
                AttrEdit edit = new AttrEdit();
                foreach (JProperty p in set == null ? new List<JProperty>() : set.Properties().ToList())
                {
                    string n = p.Name.StartsWith("Ax_", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(3) : p.Name;
                    if (string.Equals(n, "Type", StringComparison.OrdinalIgnoreCase) && g.Key == AxGeomKind.Domain) n = "FEType";
                    Key k = Keys.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
                    if (k == null) throw new AxApiException(LoadKeys.Any(x => string.Equals(AxKeys.BaseKey("Ax_" + n), x, StringComparison.OrdinalIgnoreCase)) ? "Give loads with loads, not in set. " + Calls.First(c => c.Name == "tag").Help : "There is no attribute \"" + p.Name + "\". Use " + string.Join(", ", Keys.Select(x => x.Name)) + ".");
                    string v = p.Value.Type == JTokenType.Array ? string.Join(k.Name == "Parts" || k.Name == "HingeDomains" || k.Name == "LoadTargets" ? ";" : ",", p.Value.Select(x => Str(new JObject { { "v", x } }, "v"))) : Str(set, p.Name).Trim();
                    if (v.Length > 0)
                    {
                        string why;
                        if (k.Name == "Type")
                        {
                            string t = g.Key == AxGeomKind.Point ? (string.Equals(v, "Simple", StringComparison.OrdinalIgnoreCase) ? "Simple" : null) : AxSchema.NormalizeLineType(v);
                            if (t == null) throw new AxApiException(g.Key == AxGeomKind.Point ? "A point needs no Type: a Support or a load makes it a node (Type Simple: a plain node)." : "Type \"" + v + "\" is not one for a curve. Use " + string.Join(", ", AxSchema.LineTypes) + "."); v = t;
                        }
                        else if (k.Name == "FEType") { string t = AxSchema.NormalizeSurfaceType(v); if (t == null) throw new AxApiException("Type \"" + v + "\" is not one for a surface. Use " + string.Join(", ", AxSchema.SurfaceTypes) + "."); v = t; }
                        else if (k.Ok != null && !k.Ok(v, units, out why)) throw new AxApiException(k.Name + " \"" + v + "\": " + why + ". " + Say(k).Trim());
                        if (k.Name == "Material" || k.Name == "Section") foreach (string one in v.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0))
                        {
                            bool material = k.Name == "Material"; double b, h; if (!looked) { catalog = AxCatalog.FindDefault(); looked = true; }
                            if (!(material ? lib.MaterialNames() : lib.SectionNames()).Exists(x => AxLibrary.SameName(x, one)))
                            {
                                if ((material || !AxLibrary.TryParseRect(one, out b, out h)) && catalog != null && !(material ? catalog.Materials.Any(m => AxLibrary.SameName(m.Name, one)) : catalog.Sections.Any(s => AxLibrary.SameName(s.Name, one))))
                                {
                                    string near = string.Join(", ", Near(catalog, one, material).Take(5));
                                    throw new AxApiException(k.Name + " \"" + one + "\" is not in AxisVM's catalogue." + (near.Length > 0 ? " Near it: " + near + "." : "") + " Search with catalog {\"words\": \"...\"}" + (material ? "." : ", or give width x height in mm such as 300x500."));
                                }
                                if (catalog == null) notes.Add("The catalogue of AxisVM is not on this computer, so \"" + one + "\" could not be checked (toolbox tool rhino_catalog writes it).");
                                if (!added.Contains(one)) added.Add(one); if (material) lib.EnsureMaterial(one); else lib.EnsureSection(one);
                            }
                        }
                    }
                    edit.Scalars["Ax_" + k.Name] = v;
                }
                foreach (IGrouping<string, RhinoObject> same in g.GroupBy(o => TypeAfter(o, edit, g.Key)))
                {
                    // an attribute that does not belong on the type would be taken off again without a word
                    foreach (string key in edit.Scalars.Where(k => k.Value.Length > 0).Select(k => k.Key))
                        if (!Applies(g.Key, same.Key, key)) throw new AxApiException(key.Substring(3) + " does not belong on " + (g.Key == AxGeomKind.Point ? "a point" : same.Key) + ". " + Help(doc, new JObject { { "about", g.Key == AxGeomKind.Point ? "Point" : same.Key } }));
                    if (g.Key != AxGeomKind.Point && same.Key.Length == 0) throw new AxApiException(Count(same.Count(), g.Key == AxGeomKind.Line ? "curve" : "surface") + " (" + same.First().Id + ") has no Type yet. Give one in set: " + string.Join(", ", g.Key == AxGeomKind.Line ? AxSchema.LineTypes : AxSchema.SurfaceTypes) + ".");
                }
                if (loads == null) { foreach (RhinoObject o in g) Put(todo, o, edit, g.Key); continue; }

                Dictionary<string, List<string>> made = new Dictionary<string, List<string>>();
                foreach (JToken t in loads)
                {
                    string key; LoadKind kind; LoadRow row = Load(t as JObject, g.Key, out key, out kind); string text = row.Format(kind);
                    foreach (IGrouping<string, RhinoObject> same in g.GroupBy(o => TypeAfter(o, edit, g.Key))) if (!Applies(g.Key, same.Key, key)) throw new AxApiException("A " + same.Key + " cannot carry this load: " + text + ".");
                    if (!made.ContainsKey(key)) made[key] = new List<string>(); made[key].Add(text);
                    if (!lib.LoadCaseNames().Exists(x => AxLibrary.SameName(x, row.Case))) { lib.EnsureLoadCase(row.Case); added.Add(row.Case); }
                }
                foreach (RhinoObject o in g)
                {
                    AttrEdit own = new AttrEdit(); foreach (var kv in edit.Scalars) own.Scalars[kv.Key] = kv.Value;
                    foreach (string fam in LoadKeys)
                    {
                        List<string> list = Yes(a, "add_loads") ? AttrReader.GetAttributeList(o, fam) : new List<string>(); if (made.ContainsKey(fam)) list.AddRange(made[fam]);
                        if (Applies(g.Key, TypeAfter(o, edit, g.Key), fam)) own.Families[fam] = list;
                    }
                    Put(todo, o, own, g.Key);
                }
            }
            string did = Count(todo.Count, "object") + ": " + string.Join(", ", todo.GroupBy(t => TypeAfter(t.Key, t.Value.Key, t.Value.Value)).Select(g => g.Count() + " " + (g.Key.Length == 0 ? "Point" : g.Key)));
            if (added.Count > 0) notes.Add("Added to the library of this file: " + string.Join(", ", added.Distinct()) + ".");
            if (Yes(a, "dry_run")) Held(todo.Any(t => t.Value.Value == AxGeomKind.Line), set, notes); if (Yes(a, "dry_run")) return "Checked, nothing changed. " + did + "." + Notes(notes);
            uint undo = doc.BeginUndoRecord("AxisBridge: tag");
            try { foreach (var t in todo) AttrWriter.ApplyEdit(doc, new[] { t.Key }, t.Value.Key, t.Value.Value); if (added.Count > 0) lib.Save(doc); }
            finally { doc.EndUndoRecord(undo); }
            Held(todo.Any(t => t.Value.Value == AxGeomKind.Line), set, notes);
            foreach (RhinoObject o in todo.Select(t => doc.Objects.FindId(t.Key.Id))) foreach (string lack in Lacks(o)) if (!notes.Contains(lack)) notes.Add(lack);
            return "Tagged " + did + "." + Notes(notes) + "\n" + string.Join("\n", todo.Take(5).Select(t => Line(doc.Objects.FindId(t.Key.Id)))) + (todo.Count > 5 ? "\n..." : "");
        }
        private static void Held(bool curves, JObject set, List<string> notes)
        {
            if (curves && set != null && set.Properties().Any(p => p.Name.EndsWith("Support", StringComparison.OrdinalIgnoreCase) && !p.Name.EndsWith("SurfaceSupport", StringComparison.OrdinalIgnoreCase) && p.Value.ToString().Trim().Length > 0))
                notes.Add("This Support holds the WHOLE LENGTH of the curve, as a wall under it does. A beam that stands on its two ends needs no Support on the curve (take it off with \"Support\": \"\"): tag the points at its ends. Hinged ends are \"Release\": \"pin\".");
        }
        private static void Put(List<KeyValuePair<RhinoObject, KeyValuePair<AttrEdit, AxGeomKind>>> to, RhinoObject o, AttrEdit e, AxGeomKind k) { to.Add(new KeyValuePair<RhinoObject, KeyValuePair<AttrEdit, AxGeomKind>>(o, new KeyValuePair<AttrEdit, AxGeomKind>(e, k))); }
        private static string Notes(IEnumerable<string> notes) { return string.Concat(notes.Distinct().Select(n => "\nNote: " + n)); }
        private static bool Applies(AxGeomKind kind, string type, string key) { return kind == AxGeomKind.Line ? AxSchema.LineKeyApplies(type, key) : kind == AxGeomKind.Domain ? AxSchema.SurfaceKeyApplies(type, key) : AxSchema.PointKeyApplies(key); }
        private static string TypeAfter(RhinoObject o, AttrEdit e, AxGeomKind kind)
        {
            if (kind == AxGeomKind.Point) return ""; string key = kind == AxGeomKind.Line ? AxKeys.Type : AxKeys.FeType, v;
            if (!e.Scalars.TryGetValue(key, out v)) v = AttrReader.GetAttribute(o, key);
            return (kind == AxGeomKind.Line ? AxSchema.NormalizeLineType(v) : AxSchema.NormalizeSurfaceType(v)) ?? "";
        }
        private static IEnumerable<string> Lacks(RhinoObject o)
        {
            Dictionary<string, string> at = AttrReader.GetAxAttributes(o); string t = TypeOf(o); Func<string, bool> no = k => !at.ContainsKey(k);
            if ((t == AxSchema.Beam || t == AxSchema.Rib || t == AxSchema.Truss) && (no(AxKeys.Material) || no(AxKeys.Section))) yield return "A " + t + " without a material or a section cannot be calculated.";
            if ((t == AxSchema.Shell || t == AxSchema.Plate || t == AxSchema.Membrane) && (no(AxKeys.Material) || no(AxKeys.Thickness))) yield return "A " + t + " without a material or a thickness cannot be calculated.";
            if (t == AxSchema.Spring && no(AxKeys.Stiffness)) yield return "A Spring needs a Stiffness.";
        }

        private static readonly string[] LoadArgs = { "case", "q", "q2", "from", "to", "force", "at", "system" };
        private static double[] Vector(JObject o, string key, bool moments)
        {
            JArray v = o[key] as JArray; double[] r = new double[6];
            if (v == null || v.Count != 3 && v.Count != 6) throw new AxApiException(key + " must be [x,y,z]" + (moments ? " or [x,y,z,mx,my,mz]" : "") + "; down is negative z, such as [0,0,-5].");
            if (v.Count == 6 && !moments) throw new AxApiException(key + " on a surface has three values, [x,y,z].");
            for (int i = 0; i < v.Count; i++) { if (v[i].Type != JTokenType.Float && v[i].Type != JTokenType.Integer) throw new AxApiException(key + ": \"" + v[i] + "\" is not a number."); r[i] = (double)v[i]; }
            if (r.All(x => x == 0)) throw new AxApiException(key + " is zero."); return r;
        }
        private static double Ratio(JObject o, string key, double def)
        {
            JToken t = o[key]; if (t == null) return def; double d; if (t.Type == JTokenType.Array || !double.TryParse(Str(o, key), NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d < 0 || d > 1) throw new AxApiException(key + " must be a number from 0 (start) to 1 (end of the curve)."); return d;
        }
        private static LoadRow Load(JObject o, AxGeomKind on, out string key, out LoadKind kind)
        {
            if (o == null) throw new AxApiException("A load is an object, such as {\"case\": \"Live\", \"q\": [0,0,-5]}.");
            foreach (JProperty p in o.Properties()) if (!LoadArgs.Contains(p.Name)) throw new AxApiException("A load has no \"" + p.Name + "\". Use " + string.Join(", ", LoadArgs) + ".");
            LoadRow r = new LoadRow { Case = Str(o, "case").Trim() }; if (r.Case.Length == 0) throw new AxApiException("Each load needs its load case, such as \"case\": \"Live\"."); if (r.Case.IndexOfAny(new[] { ';', '=' }) >= 0) throw new AxApiException("A load case name cannot have ; or = in it.");
            string sys = Str(o, "system"); if (sys.Length > 0) { string known = new[] { "Global", "Local", "Projected" }.FirstOrDefault(x => string.Equals(x, sys, StringComparison.OrdinalIgnoreCase)); if (known == null || known == "Projected" && on != AxGeomKind.Domain) throw new AxApiException("system is Global or Local; Projected only on surfaces."); r.System = known; }
            bool q = o["q"] != null, f = o["force"] != null; if (q == f) throw new AxApiException("A load has either q (per metre or per square metre) or force (at one place).");
            if (q)
            {
                if (on == AxGeomKind.Point) throw new AxApiException("A point carries force, not q."); if (o["at"] != null) throw new AxApiException("q has no at; use from and to.");
                key = AxKeys.DistLoad; r.V = Vector(o, "q", on == AxGeomKind.Line);
                if (on == AxGeomKind.Domain) { kind = LoadKind.SurfaceArea; if (o["q2"] != null || o["from"] != null || o["to"] != null) throw new AxApiException("An area load covers the whole surface; q2, from and to are for curves."); return r; }
                kind = LoadKind.MemberDist; r.From = Ratio(o, "from", 0); r.To = Ratio(o, "to", 1); if (r.To <= r.From) throw new AxApiException("to must be more than from."); if (o["q2"] != null) r.V2 = Vector(o, "q2", true); return r;
            }
            if (o["q2"] != null || o["from"] != null || o["to"] != null) throw new AxApiException("q2, from and to belong to q, not to force."); r.V = Vector(o, "force", true);
            if (on == AxGeomKind.Point) { if (o["at"] != null) throw new AxApiException("A load on a point has no at."); if (r.System != "Global") throw new AxApiException("A load on a point is always Global."); key = AxKeys.NodalLoad; kind = LoadKind.Nodal; return r; }
            key = AxKeys.PointLoad; if (on == AxGeomKind.Line) { kind = LoadKind.MemberPoint; r.Pos = Ratio(o, "at", 0.5); return r; }
            JArray at = o["at"] as JArray; if (at == null || at.Count != 3) throw new AxApiException("A point load on a surface needs at: [x,y,z] in the units of this file."); kind = LoadKind.SurfacePoint; r.X = (double)at[0]; r.Y = (double)at[1]; r.Z = (double)at[2]; return r;
        }

        private static string Clear(RhinoDoc doc, JObject a)
        {
            List<RhinoObject> o = Objects(doc, a, "").Where(Tagged).ToList(); uint undo = doc.BeginUndoRecord("AxisBridge: clear"); try { AttrWriter.ClearAxAttributes(doc, o); } finally { doc.EndUndoRecord(undo); }
            return "Attributes taken off " + Count(o.Count, "object") + ".";
        }

        private static string Squeeze(string s) { return (s ?? "").Replace(" ", "").ToLowerInvariant(); }
        private static IEnumerable<string> Near(AxCatalog c, string words, bool material)
        {
            string w = Squeeze(words), start = new string(w.TakeWhile(char.IsLetter).ToArray()); IEnumerable<string> all = material ? c.Materials.Select(m => m.Name) : c.Sections.Select(s => s.Name);
            List<string> hits = all.Where(n => Squeeze(n).Contains(w)).Distinct().ToList(); if (hits.Count > 0 || start.Length == 0) return hits; return all.Where(n => Squeeze(n).StartsWith(start)).Distinct();
        }
        private static string Catalog(RhinoDoc doc, JObject a)
        {
            string w = Squeeze(Str(a, "words")); if (w.Length == 0) throw new AxApiException("Give words, such as \"ipe300\" or \"gl24\"."); int limit = Whole(a, "limit", 20);
            AxCatalog c = AxCatalog.FindDefault(); if (c == null) throw new AxApiException("The catalogue is not on this computer yet. Run the toolbox tool rhino_catalog in AxisVM once.");
            List<string> hits = c.Materials.Where(m => Squeeze(m.Name).Contains(w)).Select(m => m.Name + " | material, " + m.Type + ", " + m.Code).Concat(c.Sections.Where(s => Squeeze(s.Name).Contains(w)).Select(s => s.Name + " | section, " + s.Table)).ToList();
            if (hits.Count == 0) throw new AxApiException("Nothing in the catalogue has \"" + Str(a, "words") + "\" in its name.");
            return hits.Count + " found" + (hits.Count > limit ? ", the first " + limit : "") + ":\n" + string.Join("\n", hits.Take(limit));
        }

        private static readonly string[] CombinationTypes = { "ULS", "SLSChar", "SLSFreq", "SLSQuasi", "ULSSeismic", "ULSExceptional", "Other" };
        private static string Library(RhinoDoc doc, JObject a)
        {
            AxLibrary lib = AxLibrary.Load(doc); int n = 0;
            foreach (string m in Texts(a, "materials")) if (!lib.MaterialNames().Exists(x => AxLibrary.SameName(x, m)) && lib.EnsureMaterial(m)) n++;
            foreach (string s in Texts(a, "sections")) if (!lib.SectionNames().Exists(x => AxLibrary.SameName(x, s)) && lib.EnsureSection(s)) n++;
            foreach (string c in Texts(a, "load_cases")) if (lib.EnsureLoadCase(c)) n++;
            if (a["combinations"] != null)
            {
                JArray list = a["combinations"] as JArray; if (list == null) throw new AxApiException("combinations must be a list. " + Calls.First(c => c.Name == "library").Help);
                foreach (JToken t in list)
                {
                    JObject o = t as JObject, terms = o == null ? null : o["terms"] as JObject; string name = o == null ? "" : Str(o, "name").Trim(), type = o == null ? "" : Str(o, "type").Trim(); if (type.Length == 0) type = "ULS";
                    if (name.Length == 0 || terms == null || !terms.HasValues) throw new AxApiException("A combination needs name and terms, such as {\"name\": \"ULS 1\", \"type\": \"ULS\", \"terms\": {\"Dead\": 1.35, \"Live\": 1.5}}.");
                    string known = CombinationTypes.FirstOrDefault(x => string.Equals(x, type, StringComparison.OrdinalIgnoreCase)); if (known == null) throw new AxApiException("Combination type \"" + type + "\" is not known. Use " + string.Join(", ", CombinationTypes) + ".");
                    LibCombination c = new LibCombination { Name = name, Type = known };
                    foreach (JProperty p in terms.Properties()) { if (!lib.LoadCaseNames().Exists(x => AxLibrary.SameName(x, p.Name))) throw new AxApiException("Combination " + name + " uses the load case \"" + p.Name + "\", which is not there. Load cases: " + string.Join(", ", lib.LoadCaseNames()) + "."); double f; if (!double.TryParse(Str(terms, p.Name), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) throw new AxApiException("The factor of " + p.Name + " is not a number."); c.Terms.Add(new LibCombinationTerm { Case = lib.LoadCaseNames().First(x => AxLibrary.SameName(x, p.Name)), Factor = f }); }
                    lib.Combinations.RemoveAll(x => AxLibrary.SameName(x.Name, name)); lib.Combinations.Add(c); n++;
                }
            }
            if (n > 0) { lib.Save(doc); doc.Modified = true; }
            return (a.HasValues ? n + " added or changed.\n" : "") + "Materials: " + string.Join(", ", lib.MaterialNames()) + "\nSections: " + string.Join(", ", lib.SectionNames()) + "\nLoad cases: " + string.Join(", ", lib.LoadCaseNames()) + "\nCombinations: " + (lib.Combinations.Count == 0 ? "none" : string.Join("; ", lib.Combinations.Select(c => c.Name + " (" + c.Type + ") = " + string.Join(" + ", c.Terms.Select(t => F(t.Factor) + " " + t.Case)))));
        }

        private static List<string> Doubts(RhinoDoc doc, List<RhinoObject> tagged)
        {
            List<string> d = tagged.SelectMany(o => Lacks(o).Select(l => new { l, o })).GroupBy(x => x.l).Select(g => g.Key + " " + g.Count() + ": " + string.Join(", ", g.Take(3).Select(x => x.o.Id.ToString()))).ToList();
            if (!tagged.Any(o => AttrReader.GetAttribute(o, AxKeys.Support) != null || AttrReader.GetAttribute(o, AxKeys.SurfaceSupport) != null)) d.Add("Nothing has a support yet. If the person did not ask for supports, say so and leave it. Otherwise tag the points where it stands (add points there when there are none), not the beams: a Support on a curve holds its whole length.");
            if (!tagged.Any(o => LoadKeys.Any(k => AttrReader.GetAttributeList(o, k).Count > 0))) d.Add("Nothing has a load. The self weight is not in the model either: add it in AxisVM.");
            foreach (var g in tagged.Where(o => o.Geometry is Rhino.Geometry.Curve).GroupBy(o => { Rhino.Geometry.Curve c = (Rhino.Geometry.Curve)o.Geometry; string p = Round(c.PointAtStart), q = Round(c.PointAtEnd); return string.CompareOrdinal(p, q) < 0 ? p + q + Round(c.PointAt(c.Domain.Mid)) : q + p + Round(c.PointAt(c.Domain.Mid)); }).Where(g => g.Count() > 1).Take(5)) d.Add("Curves on the same place: " + string.Join(", ", g.Select(o => o.Id.ToString())) + ".");
            return d;
        }
        private static string Round(Rhino.Geometry.Point3d p) { return Math.Round(p.X, 3) + "," + Math.Round(p.Y, 3) + "," + Math.Round(p.Z, 3) + ";"; }

        private static string Check(RhinoDoc doc, JObject a)
        {
            ExportResult r; ModelExporter.Build(doc, false, false, out r); List<RhinoObject> tagged = All(doc).Where(Tagged).ToList(); if (tagged.Count == 0) throw new AxApiException("Nothing is tagged yet. Use tag.");
            List<string> d = r.Warnings.Concat(Doubts(doc, tagged)).ToList();
            return Counts(r) + (r.SkippedUntagged > 0 ? " " + r.SkippedUntagged + " without attributes are left out." : "") + (d.Count == 0 ? "\nNothing doubtful found." : "\n" + string.Join("\n", d.Take(30).Select(x => "- " + x)) + (d.Count > 30 ? "\n... " + (d.Count - 30) + " more" : ""));
        }
        private static string Counts(ExportResult r) { return Count(r.PointCount, "point") + ", " + Count(r.LineCount, "curve") + ", " + Count(r.DomainCount, "surface") + "."; }

        private static string LinkFile(RhinoDoc doc, JObject a, bool make)
        {
            string p = Str(a, "file").Trim().Trim('"'); if (p.Length == 0) p = AxLinkSync.LinkPath(doc);
            if (p.Length == 0) { if (!make || string.IsNullOrEmpty(doc.Path)) throw new AxApiException("Give file, a full path ending in .axlink.json" + (string.IsNullOrEmpty(doc.Path) ? " (this Rhino file is not saved yet)." : ".")); p = Path.Combine(Path.GetDirectoryName(doc.Path), Path.GetFileNameWithoutExtension(doc.Path) + ".axlink.json"); }
            if (!Path.IsPathRooted(p)) throw new AxApiException("file must be a full path, such as C:\\Projects\\Hall.axlink.json."); if (make && !p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new AxApiException("The link file must end in .axlink.json."); if (make && !Directory.Exists(Path.GetDirectoryName(p))) throw new AxApiException("There is no folder " + Path.GetDirectoryName(p) + ".");
            if (!make && !File.Exists(p)) throw new AxApiException("There is no file " + p + "."); return p;
        }
        private static string Send(RhinoDoc doc, JObject a)
        {
            string file = LinkFile(doc, a, true); List<RhinoObject> tagged = All(doc).Where(Tagged).ToList(); if (tagged.Count == 0) throw new AxApiException("Nothing is tagged yet; nothing was written. Use tag first.");
            AxLinkSync.LinkStatus was = AxLinkSync.Status(doc, file); ExportResult r = AxLinkSync.Send(doc, file); List<string> d = r.Warnings.Concat(Doubts(doc, tagged)).ToList();
            if (was.AxisVmNew) d.Insert(0, "AxisVM has changes that are not loaded here yet. Where both changed the same object, the next rhino_load takes Rhino's.");
            return "Sent " + Counts(r) + " File: " + file + Notes(d.Take(20)) + "\nNext, in AxisVM: rhino_load {\"file\": \"" + file.Replace("\\", "\\\\") + "\"}";
        }
        private static string LoadBack(RhinoDoc doc, JObject a)
        {
            bool delete = Yes(a, "delete"); AxLinkSync.LoadResult r = AxLinkSync.Load(doc, LinkFile(doc, a, false), n => delete);
            return r.NothingNew ? string.Join(" ", r.Notes) : r.Moved + " moved, " + r.Updated + " with new properties, " + r.Created + " new, " + r.Deleted + " deleted, " + r.Unchanged + " unchanged." + (r.Library.Total > 0 ? " " + r.Library.Total + " names added to the library." : "") + Notes(r.Notes);
        }

        private static string WriteResults(RhinoDoc doc, JObject a)
        {
            List<Guid> on = a["ids"] == null && a["select"] == null ? null : Objects(doc, a, "tagged").Select(o => o.Id).ToList();
            if (Yes(a, "remove")) return ResultsWindow.Take(doc, on) + " object(s) cleared of results and properties.";
            ResultFile f = ResultsWindow.Open(doc, ResultsPath(doc, a), false); Func<string, List<string>> names = k => a[k] == null ? null : a[k].Type == JTokenType.Array ? a[k].Select(x => x.ToString().Trim()).ToList() : new List<string> { a[k].ToString().Trim() };
            AttributeChoice c = new AttributeChoice { EachCase = Yes(a, "each_case"), Properties = a["properties"] == null || Yes(a, "properties") }; List<string> want = names("kinds");
            if (want != null) c.Kinds = want.Select(w => f.Kinds.FirstOrDefault(k => string.Equals(k.Key, w, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Name, w, StringComparison.OrdinalIgnoreCase)) ?? throw new AxApiException("The file has no \"" + w + "\". Kinds: " + string.Join(", ", f.Kinds.Select(k => k.Key)) + ".")).ToList();
            want = names("cases"); if (want != null) c.Cases = want.Select(w => f.Cases.FirstOrDefault(k => string.Equals(k.Title, w, StringComparison.OrdinalIgnoreCase)) ?? f.Cases.FirstOrDefault(k => string.Equals(k.Name, w, StringComparison.OrdinalIgnoreCase)) ?? throw new AxApiException("The file has no case \"" + w + "\". Cases: " + string.Join(", ", f.Cases.Select(k => k.Title)) + ".")).ToList();
            want = names("values");
            if (want != null)
            {
                foreach (string w in want) if (!(c.Kinds ?? f.Kinds).Any(k => k.Components.Any(x => string.Equals(x.Name, w, StringComparison.OrdinalIgnoreCase) || string.Equals(ResultAttributes.Ascii(x.Name), w, StringComparison.OrdinalIgnoreCase)))) throw new AxApiException("No kind in the file has a value \"" + w + "\". Use " + string.Join(", ", (c.Kinds ?? f.Kinds).SelectMany(k => k.Components.Select(x => x.Name)).Distinct()) + ".");
                c.Components = new HashSet<string>(want, StringComparer.OrdinalIgnoreCase);
            }
            string left; int n = ResultsWindow.Write(doc, f, c, on, out left); if (n == 0) throw new AxApiException("No object of this Rhino file is in the results." + left + " Send the model from this file, load it in AxisVM, and run results_to_rhino.");
            return n + " object(s) got attributes." + left + (f.Properties.Count == 0 && c.Properties ? " The file has no section and material values: it was written by an older toolbox." : "") + " Read them with: read.";
        }

        private static string ResultsPath(RhinoDoc doc, JObject a)
        {
            string p = Str(a, "file").Trim().Trim('"'); if (p.Length == 0) p = ResultsWindow.Find(doc); else if (!p.EndsWith(ResultFile.Extension, StringComparison.OrdinalIgnoreCase)) p = ResultFile.PathFor(p);
            if (p.Length == 0 || !File.Exists(p)) throw new AxApiException("There is no results file" + (p.Length > 0 ? " at " + p : "") + ". In AxisVM: the toolbox tool results_to_rhino with the link file.");
            return p;
        }

        private static string ReadResults(RhinoDoc doc, JObject a)
        {
            string p = ResultsPath(doc, a); ResultFile f = ResultsWindow.Open(doc, p, Yes(a, "show")); string want = Str(a, "kind").Trim(), head = f.Title + ", written " + File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm") + ".";
            string there = "Kinds: " + string.Join("; ", f.Kinds.Select(k => k.Key + " (" + string.Join(", ", k.Components.Select(c => c.Name)) + ")")) + "\nCases: " + string.Join(", ", f.Cases.Select(c => c.Title));
            if (want.Length == 0) return head + "\n" + there;
            ResultKind kind = f.Kinds.FirstOrDefault(k => string.Equals(k.Key, want, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Name, want, StringComparison.OrdinalIgnoreCase)); if (kind == null) throw new AxApiException("The file has no \"" + want + "\". " + there);
            string part = Str(a, "value").Trim(); int one = part.Length == 0 ? -1 : Array.FindIndex(kind.Components, c => string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase)); if (part.Length > 0 && one < 0) throw new AxApiException(kind.Key + " has no \"" + part + "\". Use " + string.Join(", ", kind.Components.Select(c => c.Name)) + ".");
            string name = Str(a, "case").Trim(); bool max = name == "" || name.ToLowerInvariant() == "max", min = name == "" || name.ToLowerInvariant() == "min"; ResultCase cs = null;
            if (!max && !min) { cs = f.Cases.FirstOrDefault(c => string.Equals(c.Title, name, StringComparison.OrdinalIgnoreCase)) ?? f.Cases.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)); if (cs == null) throw new AxApiException("The file has no case \"" + name + "\". Cases: " + string.Join(", ", f.Cases.Select(c => c.Title)) + "."); }
            HashSet<string> only = a["ids"] == null && a["select"] == null ? null : new HashSet<string>(Objects(doc, a, "tagged").Select(o => o.Id.ToString()), StringComparer.OrdinalIgnoreCase);
            Func<ResultRow, bool> mine = r => only == null || r.Element.Rhino.Any(g => only.Contains(g.Contains("_f") ? g.Substring(0, g.LastIndexOf("_f", StringComparison.Ordinal)) : g));

            List<ResultTable> tables = f.Cases.Where(c => cs == null || c == cs).Select(c => f.Table(kind, c)).Where(t => t != null).ToList(); int limit = Whole(a, "limit", 30);
            // per element the governing value of each component, with its place and case
            var rows = new List<Tuple<double, string>>();
            for (int i = 0; i < kind.Components.Length; i++)
            {
                if (one >= 0 && i != one) continue; ResultComponent comp = kind.Components[i];
                foreach (bool largest in new[] { true, false })
                {
                    if (cs == null && (largest ? !max : !min)) continue;
                    foreach (var g in ResultMath.Envelope(tables, i, largest).Where(r => mine(r.Key)).GroupBy(r => r.Key.Element))
                    {
                        var best = largest ? g.OrderByDescending(r => r.Key.Values[i]).First() : g.OrderBy(r => r.Key.Values[i]).First(); double v = best.Key.Values[i]; if (Math.Abs(v) < 1e-9) continue;
                        rows.Add(Tuple.Create(Math.Abs(v), string.Join(" | ", new[] { g.Key.Title + (g.Key.Section.Length > 0 ? " " + g.Key.Section : ""), comp.Name + " " + (largest ? "max" : "min"), F(v) + " " + comp.Unit, best.Key.At, best.Value.Title, g.Key.Rhino.Count > 0 ? string.Join(" ", g.Key.Rhino) : "drawn in AxisVM" })));
                    }
                }
            }
            List<string> lines = rows.OrderByDescending(r => r.Item1).Select(r => r.Item2).Distinct().ToList(); if (lines.Count == 0) throw new AxApiException("No values for these objects in " + kind.Key + ".");
            return head + " " + kind.Name + ", " + kind.Axes + ".\nelement | value | | place | case | Rhino object\n" + string.Join("\n", lines.Take(limit)) + (lines.Count > limit ? "\n... " + (lines.Count - limit) + " more rows; give value, ids or limit." : "") + Notes(tables.SelectMany(t => t.Notes).Take(5));
        }
    }
}
