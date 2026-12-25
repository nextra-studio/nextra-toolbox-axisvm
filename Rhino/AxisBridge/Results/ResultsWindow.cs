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
            if (open != null && !open.IsDisposed) open.Close();
            uint serial = doc.RuntimeSerialNumber;
            open = new ResultsForm(null, file, new ResultHost
            {
                Program = "Rhino",
                Select = e => Select(RhinoDoc.FromRuntimeSerialNumber(serial), e),
                Selected = e => Selected(RhinoDoc.FromRuntimeSerialNumber(serial), e),
                Paint = v => Paint(RhinoDoc.FromRuntimeSerialNumber(serial), file, v)
            });
            open.Show(AttrCommandRunner.RhinoOwner());
            return file;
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
