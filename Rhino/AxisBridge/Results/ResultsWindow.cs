using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisBridge.Commands;
using AxisBridge.Link;
using Nextra.Results;
using Rhino;
using Rhino.DocObjects;

namespace AxisBridge.Results
{
    /// <summary>The results window of AxisVM, in Rhino: read from the results file, linked to the Rhino objects.</summary>
    internal static class ResultsWindow
    {
        private const string PathKey = "AxisBridge.ResultsPath";
        private static ResultsForm open; private static ResultConduit conduit;

        /// <summary>The results file used last, or the one that belongs to the link file or the Rhino file. "" when there is none.</summary>
        public static string Find(RhinoDoc doc)
        {
            string last = doc.Strings.GetValue(PathKey) ?? "";
            foreach (string p in new[] { last, Beside(AxLinkSync.LinkPath(doc)), Beside(doc.Path) }) if (p.Length > 0 && File.Exists(p)) return p;
            return "";
        }
        private static string Beside(string file) { try { return string.IsNullOrEmpty(file) ? "" : ResultFile.PathFor(file); } catch (ArgumentException) { return ""; } }

        /// <summary>Opens the window; throws with a sentence for the user when the file cannot be read.</summary>
        public static ResultFile Open(RhinoDoc doc, string path, bool show)
        {
            ResultFile file = ResultFile.Read(path);
            doc.Strings.SetString(PathKey, path);
            if (!show) return file;
            if (file.Tables.Count == 0) { RhinoApp.WriteLine("AxResults: this file holds sections and materials, no results. " + ToObjects(doc, file, true)); return file; }
            if (open != null && !open.IsDisposed) open.Close();
            uint serial = doc.RuntimeSerialNumber;
            open = new ResultsForm(null, file, new ResultHost
            {
                Program = "Rhino",
                Select = e => Select(RhinoDoc.FromRuntimeSerialNumber(serial), e),
                Selected = e => Selected(RhinoDoc.FromRuntimeSerialNumber(serial), e),
                Paint = v => Paint(RhinoDoc.FromRuntimeSerialNumber(serial), file, v),
                MoreText = "Write on objects", More = () => ToObjects(RhinoDoc.FromRuntimeSerialNumber(serial), file, true)
            });
            open.Show(AttrCommandRunner.RhinoOwner());
            return file;
        }

        // ------------------------------------------------------------------ results as attributes

        /// <summary>Asks what to write (or takes the usual choice) and writes it. Returns the sentence for the user.</summary>
        public static string ToObjects(RhinoDoc doc, ResultFile file, bool ask)
        {
            if (doc == null) return "The Rhino file is closed.";
            HashSet<string> inFile = new HashSet<string>(file.Model.Concat(file.Tables.SelectMany(t => t.Rows).Select(r => r.Element)).Distinct().SelectMany(Ids).Where(i => doc.Objects.FindId(i) != null).Select(i => i.ToString()), StringComparer.OrdinalIgnoreCase);
            List<Guid> chosen = doc.Objects.GetSelectedObjects(false, false).Select(o => o.Id).ToList(); AttributeChoice choice = new AttributeChoice(); bool only = chosen.Count > 0;
            if (ask)
                using (ResultAttributesForm f = new ResultAttributesForm(file, inFile.Count, chosen.Count))
                {
                    if (f.ShowDialog(open != null && !open.IsDisposed ? (System.Windows.Forms.IWin32Window)open : AttrCommandRunner.RhinoOwner()) != System.Windows.Forms.DialogResult.OK) return "Nothing was written.";
                    choice = f.Choice; only = f.OnlySelected;
                    if (f.Remove) return Take(doc, only ? chosen : null) + " object(s) cleared of results.";
                }
            string left; int n = Write(doc, file, choice, only ? chosen : null, out left);
            return n + " object(s) got attributes." + left;
        }

        /// <summary>Writes the values on the objects, in one Undo. objects: null for all. left: what got nothing, "" when nothing was left out.</summary>
        public static int Write(RhinoDoc doc, ResultFile file, AttributeChoice choice, List<Guid> objects, out string left)
        {
            HashSet<string> wanted = objects == null ? null : new HashSet<string>(objects.Select(i => i.ToString()), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<KeyValuePair<string, string>>> all = ResultAttributes.Build(file, choice, wanted, file.ModelName + ", " + Path.GetFileName(doc.Strings.GetValue(PathKey) ?? "") + ", " + file.Written);
            int n = 0, gone = 0; uint undo = doc.BeginUndoRecord("Results as attributes");
            try
            {
                // what is no longer in the results must not keep its old values
                foreach (RhinoObject o in (objects == null ? doc.Objects.GetObjectList(new ObjectEnumeratorSettings { HiddenObjects = true, LockedObjects = true }) : objects.Select(i => doc.Objects.FindId(i))).Where(o => o != null && !all.ContainsKey(o.Id.ToString())).ToList())
                {
                    ObjectAttributes a = o.Attributes.Duplicate(); if (Clean(a)) doc.Objects.ModifyAttributes(o, a, true);
                }
                foreach (KeyValuePair<string, List<KeyValuePair<string, string>>> kv in all)
                {
                    Guid id; RhinoObject o = Guid.TryParse(kv.Key, out id) ? doc.Objects.FindId(id) : null; if (o == null) { gone++; continue; }
                    ObjectAttributes a = o.Attributes.Duplicate(); Clean(a);
                    foreach (KeyValuePair<string, string> v in kv.Value) if (v.Value.Length > 0) a.SetUserString(v.Key, v.Value);
                    if (doc.Objects.ModifyAttributes(o, a, true)) n++;
                }
            }
            finally { doc.EndUndoRecord(undo); }
            left = (objects != null && n < objects.Count ? " " + (objects.Count - n) + " selected object(s) are not in the results." : "") + (gone > 0 ? " " + gone + " object(s) of the results are no longer in this file." : "");
            return n;
        }

        /// <summary>Takes results and properties off the objects again; null: off all. Returns how many had any.</summary>
        public static int Take(RhinoDoc doc, List<Guid> objects)
        {
            int n = 0; uint undo = doc.BeginUndoRecord("Remove results from objects");
            try
            {
                foreach (RhinoObject o in (objects == null ? doc.Objects.GetObjectList(new ObjectEnumeratorSettings { HiddenObjects = true, LockedObjects = true }) : objects.Select(i => doc.Objects.FindId(i))).Where(o => o != null).ToList())
                {
                    ObjectAttributes a = o.Attributes.Duplicate(); if (Clean(a) && doc.Objects.ModifyAttributes(o, a, true)) n++;
                }
            }
            finally { doc.EndUndoRecord(undo); }
            return n;
        }
        private static bool Clean(ObjectAttributes a)
        {
            List<string> mine = a.GetUserStrings().AllKeys.Where(ResultAttributes.IsMine).ToList(); foreach (string k in mine) a.DeleteUserString(k); return mine.Count > 0;
        }

        /// <summary>Selects the Rhino objects of these elements. Returns how many were found.</summary>
        public static int Select(RhinoDoc doc, List<ResultElement> elements)
        {
            if (doc == null) return 0;
            doc.Objects.UnselectAll(); int n = 0;
            foreach (Guid id in elements.SelectMany(Ids).Distinct()) if (doc.Objects.Select(id)) n++;
            RhinoApp.WriteLine(n == 0 ? "AxResults: these elements were not made from objects in this Rhino file." : "AxResults: " + n + " object(s) selected.");
            doc.Views.Redraw(); return n;
        }

        public static HashSet<ResultElement> Selected(RhinoDoc doc, List<ResultElement> elements)
        {
            if (doc == null) return new HashSet<ResultElement>();
            HashSet<Guid> on = new HashSet<Guid>(doc.Objects.GetSelectedObjects(false, false).Select(o => o.Id));
            return new HashSet<ResultElement>(elements.Where(e => Ids(e).Any(on.Contains)));
        }

        /// <summary>Colours the Rhino model with what the window shows; null takes the colours away.</summary>
        public static void Paint(RhinoDoc doc, ResultFile file, ResultView v)
        {
            if (conduit == null) conduit = new ResultConduit();
            if (v == null || doc == null) { conduit.Hide(); return; }
            conduit.Show(ResultScene.Build(file.Model, v, new Dictionary<int, ResultElement>()), v.Title, doc);
        }

        private static IEnumerable<Guid> Ids(ResultElement e)
        {
            // one face of a polysurface is "<object id>_f2"
            foreach (string s in e.Rhino) { Guid g; int face = s.LastIndexOf("_f", StringComparison.Ordinal); if (Guid.TryParse(face > 0 ? s.Substring(0, face) : s, out g)) yield return g; }
        }
    }
}
