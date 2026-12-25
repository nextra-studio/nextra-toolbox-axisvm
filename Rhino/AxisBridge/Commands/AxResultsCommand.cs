using System;
using System.IO;
using System.Windows.Forms;
using AxisBridge.Results;
using Nextra.Results;
using Rhino;
using Rhino.Commands;
using Rhino.Input;

namespace AxisBridge.Commands
{
    /// <summary>
    /// Shows the results AxisVM sent (add-on "Results", button Send to Rhino): forces, stresses, displacements and reactions in
    /// a table and in 3D, linked to the Rhino objects. "-AxResults" asks for the file on the command line.
    /// </summary>
    public class AxResultsCommand : Command
    {
        public override string EnglishName => "AxResults";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            if (doc == null) return Result.Failure;
            string path = ResultsWindow.Find(doc);
            if (mode == RunMode.Scripted)
            {
                Result r = RhinoGet.GetString("Results file", true, ref path);
                if (r != Result.Success && r != Result.Nothing) return r;
            }
            else if (path.Length == 0)
            {
                using (OpenFileDialog d = new OpenFileDialog { Title = "Results from AxisVM", Filter = "Results from AxisVM (*" + ResultFile.Extension + ")|*" + ResultFile.Extension })
                {
                    if (d.ShowDialog(AttrCommandRunner.RhinoOwner()) != DialogResult.OK) return Result.Cancel;
                    path = d.FileName;
                }
            }
            path = (path ?? "").Trim().Trim('"');
            if (!File.Exists(path)) { RhinoApp.WriteLine("AxResults: there is no results file. In AxisVM, open Results and choose Send to Rhino."); return Result.Failure; }
            try
            {
                ResultFile f = ResultsWindow.Open(doc, path, true);
                RhinoApp.WriteLine("AxResults: " + f.Title + ", " + f.Tables.Count + " table(s).");
                return Result.Success;
            }
            catch (Exception ex) { RhinoApp.WriteLine("AxResults: " + ex.Message); return Result.Failure; }
        }
    }
}
