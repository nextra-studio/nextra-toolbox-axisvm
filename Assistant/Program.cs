using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AxisVM_plugin.Core;

namespace Nextra.Assistant
{
    /// <summary>
    /// nextra-axisvm-toolbox.exe: "mcp" serves assistants over standard input and output; the other words are the same tools as
    /// commands (nextra.axisvm and nextra.rhinogh use those).
    /// </summary>
    internal static class Program
    {
        private const string Usage = "nextra-axisvm-toolbox mcp | status | list | search <words> | help <tool> | run <tool> [name=value ... | <json> | @file | -] [--axisvm <process or file>] | reference <folder> | setup [skill] [remove] [dry]";

        private static int Main(string[] a)
        {
            // standard output carries answers only; whatever a function prints goes to standard error
            Stream raw = Console.OpenStandardOutput(); UTF8Encoding utf8 = new UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            StreamWriter answer = new StreamWriter(raw, utf8) { AutoFlush = true, NewLine = "\n" };
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Host host = new Host(); string which = null;
            int at = Array.IndexOf(a, "--axisvm"); if (at >= 0 && at + 1 < a.Length) { which = a[at + 1]; a = a.Take(at).Concat(a.Skip(at + 2)).ToArray(); }
            try
            {
                switch (a.Length == 0 ? "" : a[0])
                {
                    case "mcp": Registry.Entrance = "mcp"; new Mcp(host, answer).Serve(new StreamReader(Console.OpenStandardInput(), utf8)); return 0;
                    case "status": answer.WriteLine(Run(host, "status", null, which)); return 0;
                    case "setup":
                        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), home = Environment.GetEnvironmentVariable("NEXTRA_SETUP_HOME");   // another home: for the checks
                        answer.WriteLine(Setup.Run(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), home ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Path.Combine(home ?? local, @"NextraToolbox\backups"), a.Contains("remove"), a.Contains("dry"), a.Contains("skill"))); return 0;
                    case "list": answer.WriteLine(Registry.List()); return 0;
                    case "search": answer.WriteLine(Registry.Search(string.Join(" ", a.Skip(1)))); return 0;
                    case "help": answer.WriteLine(a.Length > 1 ? Registry.Help(a[1]) : Usage + "\n" + Registry.List()); return 0;
                    case "run": if (a.Length < 2) throw new Problem(Usage); answer.WriteLine(Run(host, a[1], Args(a.Skip(2).ToArray()), which)); return 0;
                    case "reference": answer.WriteLine(Reference.Write(a.Length > 1 ? a[1] : ".")); return 0;
                    default: answer.WriteLine(Usage); return a.Length == 0 ? 0 : 1;
                }
            }
            catch (Exception ex) { answer.WriteLine("Error: " + Host.Words(ex)); return 1; }
        }

        internal static string Run(Host host, string tool, JsonValue args, string which)
        {
            Tool t = Registry.Find(Registry.Line(tool, ref args));
            return host.Do(t.Name, t.Seconds, () => host.Run(t, args, which));
        }

        private static JsonValue Args(string[] a)
        {
            if (a.Length == 0) return null;
            string first = a[0].Trim();
            if (first == "-") { using (StreamReader r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) return Parse(r.ReadToEnd()); }
            if (first.StartsWith("@")) return Parse(File.ReadAllText(first.Substring(1)));
            if (first.StartsWith("{")) return Parse(string.Join(" ", a));
            return Registry.Words(a);
        }
        private static JsonValue Parse(string s) { try { return JsonValue.Parse(s.TrimStart('\uFEFF')); } catch (Exception ex) { throw new Problem("The arguments are not valid JSON: " + ex.Message); } }
    }

    /// <summary>The Model Context Protocol over standard input and output: one JSON message per line.</summary>
    internal sealed class Mcp
    {
        private readonly Host host; private readonly TextWriter output;
        public Mcp(Host host, TextWriter output) { this.host = host; this.output = output; }

        internal const string Instructions =
            "Nextra Toolbox for AxisVM: the toolbox functions on the model that is open in AxisVM, and the link with Rhino and Grasshopper. " +
            "Start with axt_status. Find a tool with axt_search, read its arguments with axt_help, call it with axt_run. A wrong call is answered with the corrected one: copy that. " +
            "Tools that change something take dry_run: true first; undo takes the last change back. Numbers of lines, nodes and panels change after meshing, splitting or merging: ask for them again with find. " +
            "Results are read, never calculated here: the analysis is run in AxisVM. " +
            "The checks are an aid without warranty: the engineer in charge checks input and results and is responsible. Say that once with a result that is used for design.";

        public void Serve(TextReader input)
        {
            string line; System.Collections.Generic.List<Task> running = new System.Collections.Generic.List<Task>();
            while ((line = input.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                JsonValue m; try { m = JsonValue.Parse(line); } catch (Exception ex) { Send(Error(new JsonValue(), -32700, ex.Message)); continue; }
                string method = m["method"] == null ? null : m["method"].AsString(null);
                if (method == null || m["id"] == null) continue;   // answers and notifications need nothing
                if (method == "tools/call") { running.RemoveAll(t => t.IsCompleted); running.Add(Task.Run(() => Send(Handle(m, method)))); }   // axt_status answers while another call runs
                else Send(Handle(m, method));
            }
            Task.WaitAll(running.ToArray(), 600000);
        }

        private void Send(JsonValue m) { string s = m.ToLine(); lock (output) output.WriteLine(s); }
        private static JsonValue Reply(JsonValue id, JsonValue result) { return JsonValue.Obj().Set("jsonrpc", JsonValue.Str("2.0")).Set("id", id).Set("result", result); }
        private static JsonValue Error(JsonValue id, int code, string message) { return JsonValue.Obj().Set("jsonrpc", JsonValue.Str("2.0")).Set("id", id).Set("error", JsonValue.Obj().Set("code", JsonValue.Num(code)).Set("message", JsonValue.Str(message))); }

        private JsonValue Handle(JsonValue m, string method)
        {
            JsonValue id = m["id"], p = m["params"] ?? JsonValue.Obj();
            switch (method)
            {
                case "initialize":
                    return Reply(id, JsonValue.Obj().Set("protocolVersion", JsonValue.Str(p["protocolVersion"] == null ? "2025-06-18" : p["protocolVersion"].AsString("2025-06-18")))
                        .Set("capabilities", JsonValue.Obj().Set("tools", JsonValue.Obj())).Set("serverInfo", JsonValue.Obj().Set("name", JsonValue.Str("nextra-axisvm-toolbox")).Set("version", JsonValue.Str(Toolbox.Version))).Set("instructions", JsonValue.Str(Instructions)));
                case "ping": return Reply(id, JsonValue.Obj());
                case "tools/list": return Reply(id, JsonValue.Obj().Set("tools", Front()));
                case "tools/call":
                    string text; bool bad = false;
                    try { text = Call(p["name"] == null ? "" : p["name"].AsString(""), p["arguments"] ?? JsonValue.Obj()); } catch (Exception ex) { text = Host.Words(ex); bad = true; }
                    JsonValue r = JsonValue.Obj().Set("content", JsonValue.Arr().Add(JsonValue.Obj().Set("type", JsonValue.Str("text")).Set("text", JsonValue.Str(text))));
                    return Reply(id, bad ? r.Set("isError", JsonValue.Bool(true)) : r);
                default: return Error(id, -32601, "method not found: " + method);
            }
        }

        private string Call(string name, JsonValue a)
        {
            Func<string, string> s = k => a[k] == null ? "" : a[k].AsString("");
            if (name.StartsWith("axt_")) a = Named(name, a);
            switch (name)
            {
                case "axt_status": string b = host.Busy; return b != null ? "AxisVM is busy with " + b + ". If this takes long, look at AxisVM: a window there may wait for an answer." : Program.Run(host, "status", null, s("axisvm"));
                case "axt_search": return Registry.Search(s("words"));
                case "axt_help": return s("tool").Length == 0 ? Registry.List() : Registry.Help(s("tool"));
                case "axt_run": return Program.Run(host, s("tool"), a["args"], s("axisvm"));
                default: return Program.Run(host, name, a, null);   // a tool called by its own name
            }
        }

        /// <summary>The arguments of the four front tools under their own names. Assistants often write another word for one; a word nobody knows is not passed over in silence.</summary>
        private static JsonValue Named(string tool, JsonValue a)
        {
            if (a.Type != JsonValue.JsonType.Object) throw new Problem("The arguments of " + tool + " must be an object.");
            JsonValue o = JsonValue.Obj(), rest = JsonValue.Obj();
            foreach (var kv in a.ObjectValue)
                switch (kv.Key.ToLowerInvariant())
                {
                    case "axisvm": o.Set("axisvm", kv.Value); break;
                    case "words": case "query": case "q": case "text": case "search": if (tool == "axt_search") o.Set("words", kv.Value); else rest.Set(kv.Key, kv.Value); break;
                    case "tool": case "name": case "tool_name": if (tool == "axt_help" || tool == "axt_run") o.Set("tool", kv.Value); else rest.Set(kv.Key, kv.Value); break;
                    case "args": case "arguments": case "params": if (tool == "axt_run") o.Set("args", kv.Value); else rest.Set(kv.Key, kv.Value); break;
                    default: rest.Set(kv.Key, kv.Value); break;
                }
            if (rest.ObjectValue.Count == 0) return o;
            if (tool == "axt_run" && o["args"] == null) return o.Set("args", rest);   // the tool's arguments beside its name
            string own = tool == "axt_status" ? "axisvm" : tool == "axt_search" ? "words" : tool == "axt_help" ? "tool" : "tool, args, axisvm";
            throw new Problem(tool + " has no argument \"" + string.Join("\", \"", rest.ObjectValue.Keys) + "\". It takes: " + own + "." + (tool == "axt_run" ? " The tool's own arguments go into args." : ""));
        }

        /// <summary>Four tools up front; the others are found with search, so more tools do not make every conversation longer.</summary>
        internal static JsonValue Front()
        {
            Func<string, JsonValue> text = d => JsonValue.Obj().Set("type", JsonValue.Str("string")).Set("description", JsonValue.Str(d));
            JsonValue which = text("Only with several AxisVMs open: the process number or a part of the file name. It stays chosen.");
            JsonValue args = JsonValue.Obj().Set("type", JsonValue.Str("object")).Set("description", JsonValue.Str("The tool's own arguments, as axt_help shows them.")).Set("additionalProperties", JsonValue.Bool(true));
            return JsonValue.Arr()
                .Add(One("axt_status", "What is open in AxisVM: file, size, load cases, selection, whether there are results. Call it first; it answers also while AxisVM is busy.", true, JsonValue.Obj().Set("axisvm", which)))
                .Add(One("axt_search", "Find a toolbox function by words, for example \"hinge at beam ends\" or \"results to Rhino\".", true, JsonValue.Obj().Set("words", text("What you want to do.")), "words"))
                .Add(One("axt_help", "Arguments, notes and examples of one tool. Read it before the first use of a tool.", true, JsonValue.Obj().Set("tool", text("Its name; empty for the list."))))
                .Add(One("axt_run", "Run a toolbox function on the open model. Tools: " + string.Join(", ", Registry.All.Select(t => t.Name)) + ".", Registry.ReadOnly, JsonValue.Obj().Set("tool", text("The tool's name; or the whole call as one line: joist_check lines=3-8 method=eurocode.")).Set("args", args).Set("axisvm", which), "tool"));
        }
        private static JsonValue One(string name, string line, bool reads, JsonValue properties, params string[] need)
        {
            JsonValue schema = JsonValue.Obj().Set("type", JsonValue.Str("object")).Set("properties", properties); JsonValue n = JsonValue.Arr(); foreach (string x in need) n.Add(JsonValue.Str(x)); if (need.Length > 0) schema.Set("required", n);
            return JsonValue.Obj().Set("name", JsonValue.Str(name)).Set("description", JsonValue.Str(line)).Set("inputSchema", schema)
                .Set("annotations", JsonValue.Obj().Set("readOnlyHint", JsonValue.Bool(reads)).Set("destructiveHint", JsonValue.Bool(!reads)).Set("openWorldHint", JsonValue.Bool(false)));
        }
    }

    /// <summary>tools.json and reference.md for the skill and the guide, made from the tools themselves.</summary>
    internal static class Reference
    {
        public static string Write(string folder)
        {
            Directory.CreateDirectory(folder); JsonValue all = JsonValue.Arr(); StringBuilder b = new StringBuilder("# Toolbox tools\n\nMade by `nextra-axisvm-toolbox reference` from the program itself; do not edit. Call each with `axt_run {\"tool\": ..., \"args\": {...}}`.\n");
            foreach (var g in Registry.All.GroupBy(t => t.Group))
            {
                b.Append("\n## ").Append(g.Key).Append('\n');
                foreach (Tool t in g)
                {
                    all.Add(JsonValue.Obj().Set("name", JsonValue.Str(t.Name)).Set("group", JsonValue.Str(t.Group)).Set("description", JsonValue.Str(t.Line)).Set("writes", JsonValue.Bool(t.Writes)).Set("inputSchema", Registry.Schema(t)));
                    b.Append("\n### ").Append(t.Name).Append(t.Writes ? " (writes)" : "").Append("\n\n").Append(t.Line).Append('\n');
                    if (t.Args.Length > 0) b.Append('\n');
                    foreach (Arg a in t.Args) b.Append("- `").Append(a.Name).Append('`').Append(a.Required ? " (needed)" : "").Append(": ").Append(a.Line).Append(a.Choices != null ? " Values: " + string.Join(", ", a.Choices.Select(c => "`" + c + "`")) + "." : "").Append(a.Default.Length > 0 ? " Default: `" + a.Default + "`." : "").Append('\n');
                    if (t.Notes.Length > 0) b.Append('\n').Append(string.Join("\n", t.Notes)).Append('\n');
                    foreach (Example e in t.Examples) b.Append('\n').Append(e.Line).Append(":\n\n```json\n{\"tool\": \"").Append(t.Name).Append("\", \"args\": ").Append(e.Args).Append("}\n```\n");
                }
            }
            File.WriteAllText(Path.Combine(folder, "tools.json"), all.ToJson() + "\n", new UTF8Encoding(false)); File.WriteAllText(Path.Combine(folder, "reference.md"), b.ToString(), new UTF8Encoding(false));
            return Registry.All.Count + " tools written to " + Path.GetFullPath(folder);
        }
    }
}
