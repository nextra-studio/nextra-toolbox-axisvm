using System;
using AxisBridge.Results;
using Rhino;
using Rhino.Commands;

namespace AxisBridge.Commands
{
    /// <summary>
    /// Writes results and properties from AxisVM on the Rhino objects as attributes. "-AxResultAttributes" writes the largest and
    /// smallest of everything and the properties without asking, on the selected objects or, when nothing is selected, on all.
    /// </summary>
    public class AxResultAttributesCommand : Command
    {
        public override string EnglishName => "AxResultAttributes";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            if (doc == null) return Result.Failure;
            string path = ResultsWindow.Find(doc);
            if (path.Length == 0) { RhinoApp.WriteLine("AxResultAttributes: there is no results file. In AxisVM, open Results and choose Send to Rhino, or run AxResults once and choose the file."); return Result.Failure; }
            try { RhinoApp.WriteLine("AxResultAttributes: " + ResultsWindow.ToObjects(doc, ResultsWindow.Open(doc, path, false), mode != RunMode.Scripted)); return Result.Success; }
            catch (Exception ex) { RhinoApp.WriteLine("AxResultAttributes: " + ex.Message); return Result.Failure; }
        }
    }
}
