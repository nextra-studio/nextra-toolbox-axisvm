using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;

namespace Nextra.Assistant.Tools
{
    public sealed class RhinoLoad : Tool
    {
        public RhinoLoad()
        {
            Name = "rhino_load"; Group = "4. Between models"; Writes = true; Seconds = 900; Line = "Load a model from Rhino or Grasshopper (a .axlink.json or an AxExport .json) into AxisVM, or update what an earlier load of it built.";
            Words = "import rhino grasshopper link json update axlink axexport geometry load";
            Args = new[]
            {
                new Arg("file", Kind.File, "The file Rhino (AxLink, AxExport) or Grasshopper (Send) wrote.").Need(), Arg.Choice("how", "changes: rebuild only what changed since the last load. replace: rebuild all that came from this file. add: a second copy beside it.", "changes", "replace", "add").Or("changes"),
                Arg.Choice("units", "Length unit of the file; left out: what the file says.", AxUnits.LengthUnitNames), new Arg("merge_mm", Kind.Number, "Points nearer than this are one node.").Or("1").Between(0.001, 1000), Arg.DryRun()
            };
            Examples = new[] { new Example("What would change", "{\"file\": \"C:\\\\Projects\\\\Hall.axlink.json\", \"dry_run\": true}"), new Example("Load or update", "{\"file\": \"C:\\\\Projects\\\\Hall.axlink.json\"}") };
            Notes = new[] { "What was drawn in AxisVM itself stays. One undo takes the whole load back.", "Changes made in AxisVM to objects from Rhino are lost for those that Rhino changed too: use rhino_send first.", "Run the mesh and the analysis again afterwards." };
        }

        public override void Run(Call c)
        {
            string file = c.File("file"); IAxisVMModel m = c.Model; AxUnits units;
            try { units = LinkLoader.UnitsOf(file); } catch (Exception ex) { throw new Problem(Path.GetFileName(file) + " cannot be read: " + ex.Message); }
            if (c.Has("units")) { int i = Array.IndexOf(AxUnits.LengthUnitNames, c.Str("units")); units = new AxUnits { LengthToM = AxUnits.LengthUnitFactors[i], LengthName = AxUnits.LengthUnitNames[i] }; }
            if (units == null) throw new Problem("The file does not say its length unit. Give units: " + string.Join(", ", AxUnits.LengthUnitNames) + ".");
            string how = c.Str("how"); double tol = c.Num("merge_mm") / 1000; List<string> notes = new List<string>(); bool dry = c.Flag("dry_run");
            ImportOptions o = new ImportOptions { Units = units, MergeToleranceM = tol, DryRun = dry };
            if (!dry) try { m.SaveUndo("Rhino load"); } catch { }
            LinkLoadResult r;
            try { r = LinkLoader.Load(c.App, m, file, o, how != "add", how == "changes", notes); }
            catch (Exception ex) { throw new Problem("The load stopped: " + ex.Message + (dry ? "" : " undo takes back what was built so far.")); }
            finally { try { m.Refresh(); } catch { } }
            ImportStats s = r.Stats; bool part = r.Plan != null && !r.Plan.Everything;
            c.Say((dry ? "Would load " : "Loaded ") + Path.GetFileName(file) + " (" + units.LengthName + "): " + r.Rhino.Points.Count + " points, " + r.Rhino.Lines.Count + " lines, " + r.Rhino.Domains.Count + " surfaces in the file." + (dry ? " Nothing was changed." : ""));
            if (r.Plan != null) c.Say(part ? "Only what changed: " + r.Plan.Summary() + "." : "Everything is built: " + r.Plan.Reason + ".");
            c.Say((dry ? "Would make: " : "Made: ") + string.Join(", ", new[] { P(s.NodesCreated, "nodes"), P(s.LinesCreated, "lines"), P(s.DomainsCreated, "domains"), P(s.PanelsCreated, "load panels"), P(s.SupportsCreated, "supports"), P(s.LineSupportsCreated, "line supports"), P(s.SurfaceSupportsCreated, "surface supports"), P(s.SpringsCreated, "springs"), P(s.LinksCreated + s.LineLinksCreated, "links"), P(s.RigidBodiesCreated, "rigid bodies"), P(s.HingesCreated, "edge hinges"), P(s.LoadsCreated, "loads") }.Where(x => x != null).DefaultIfEmpty("nothing")) + ".");
            if (s.AttributeErrors > 0) c.Say("ATTENTION: " + Call.Count(s.AttributeErrors, "attribute was", "attributes were") + " not understood; see the notes."); if (s.Incomplete.Count > 0) c.Say("ATTENTION: AxisVM took " + Call.Count(s.Incomplete.Count, "object", "objects") + " only in part.");
            c.Notes(notes.Take(40)); if (notes.Count > 40) c.Say("... " + (notes.Count - 40) + " more notes.");
        }
        private static string P(int n, string what) { return n > 0 ? n + " " + what : null; }
    }

    public sealed class RhinoSend : Tool
    {
        public RhinoSend()
        {
            Name = "rhino_send"; Group = "4. Between models"; Writes = true; Seconds = 600; Line = "Write what was changed in AxisVM into the link file, so Rhino can take it over (AxLink, Load from AxisVM). For results use results_to_rhino."; Words = "send export rhino back changes link grasshopper";
            Args = new[] { new Arg("file", Kind.File, "The .axlink.json this model was loaded from; a new name starts a new link.").Need(), new Arg("although_rhino_is_newer", Kind.Flag, "Send even when Rhino has sent a model that was not loaded here yet.").Or("false") };
            Examples = new[] { new Example("Send the changes", "{\"file\": \"C:\\\\Projects\\\\Hall.axlink.json\"}") };
        }
        public override void Run(Call c)
        {
            string file = c.File("file", true); if (!file.EndsWith(".axlink.json", StringComparison.OrdinalIgnoreCase)) throw new Problem("file must end in .axlink.json.");
            if (File.Exists(file) && new FileInfo(file).Length > 0 && !c.Flag("although_rhino_is_newer")) { LinkFile.Status st = LinkFile.ReadStatus(LinkFile.Read(file)); if (st.RhinoNewer && st.AxisVmBasedOnRhino.Length > 0) throw new Problem("Rhino has sent a newer model that is not loaded here yet. Load it first (rhino_load), or send anyway with although_rhino_is_newer: true; Rhino then takes only what was changed here."); }
            SendResult r = RhinoLinkSender.Send(c.Model, file);
            c.Say("Sent to " + file + ": " + r.Changed + " changed, " + r.Adopted + " new, " + r.Deleted + " deleted, " + r.Unchanged + " unchanged."); c.Say("In Rhino: AxLink, Load from AxisVM."); c.Notes(r.Notes);
        }
    }

    public sealed class RhinoCatalog : Tool
    {
        public RhinoCatalog()
        {
            Name = "rhino_catalog"; Group = "4. Between models"; Writes = true; Seconds = 900; Line = "Write AxisVM's catalogue of materials and sections to files, so Rhino can offer them by name."; Words = "catalog catalogue library sections materials list rhino names";
            Args = new[] { new Arg("folder", Kind.Text, "Where; left out: the folder Rhino looks in.") }; Examples = new[] { new Example("Where Rhino finds it", "{}") };
        }
        public override void Run(Call c)
        {
            string folder = c.Has("folder") ? c.Str("folder") : CatalogExport.DefaultFolder(); if (!Path.IsPathRooted(folder)) throw new Problem("folder must be a whole path.");
            CatalogExport.Result r = CatalogExport.Export(c.App, folder); c.Say("Wrote " + r.Materials + " materials and " + r.Sections + " sections to " + r.Folder + ".");
        }
    }
}
