using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;

namespace Nextra.Assistant.Tools
{
    /// <summary>Lists and words the timber tools share.</summary>
    internal static class Wood
    {
        public static readonly string[] Uses = { "serviceability", "with_creep", "strength" };

        public static TimberMaterial Material(Call c, string arg, List<TimberMaterial> all)
        {
            TimberMaterial m = TimberMaterials.Find(all, c.Str(arg)); if (m != null) return m;
            throw new Problem(arg + ": no timber or board \"" + c.Str(arg) + "\". " + Near("Known", c.Str(arg), all.Select(x => x.Name)));
        }
        public static Fastener Pin(Call c, string arg, List<Fastener> all)
        {
            Fastener f = Fasteners.Find(all, c.Str(arg)); if (f != null) return f;
            throw new Problem(arg + ": no fastener \"" + c.Str(arg) + "\". " + Near("Known", c.Str(arg), all.Select(x => x.Id)));
        }
        public static Joist Joist(Call c, string arg)
        {
            List<Joist> all = JoistTables.Load(); if (all.Count == 0) throw new Problem("There is no joist table on this PC. The person can build an own joist with the tool I-joist section in AxisVM, or put joists.csv in " + JoistTables.Folder + ".");
            Joist j = JoistTables.Find(all, c.Str(arg)); if (j == null) throw new Problem(arg + ": no joist \"" + c.Str(arg) + "\". " + Near("Known", c.Str(arg), all.Select(x => x.Name))); return j;
        }
        /// <summary>The names that begin alike first, at most 25.</summary>
        private static string Near(string word, string asked, IEnumerable<string> names)
        {
            string a = (asked ?? "").Replace(" ", "").ToLowerInvariant(); Func<string, int> same = n => { string b = n.Replace(" ", "").ToLowerInvariant(); int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return i; };
            List<string> all = names.ToList(); return word + ": " + string.Join(", ", all.OrderByDescending(same).Take(25)) + (all.Count > 25 ? " and " + (all.Count - 25) + " more" : "") + ".";
        }

        public static Arg[] Slip(string sheet, string rho)
        {
            return new[]
            {
                new Arg("fastener", Kind.Text, "Nail or screw as in the list, such as \"Nail 2.8x65\" or \"Screw 4.5x60\". Give this or kser_N_mm."), new Arg("kser_N_mm", Kind.Number, "Own slip modulus K_ser of one fastener, N/mm.").Between(1, 1e6), new Arg("rows", Kind.Whole, "Rows of fasteners.").Or("1").Between(1, 20),
                new Arg("edge_spacing_mm", Kind.Number, "Distance of the fasteners at the edges and joints of the sheets.").Or("150").Between(10, 2000), new Arg("inside_spacing_mm", Kind.Number, "Distance of the fasteners inside the sheet.").Or("300").Between(10, 2000),
                Arg.Choice("stiffness_for", "serviceability: K_ser. with_creep: K_ser less creep. strength: 2/3 K_ser, for ULS.", Uses).Or("serviceability"), new Arg("service_class", Kind.Whole, "1 or 2 indoors.").Or("1").Between(1, 3)
            };
        }
        /// <summary>N/mm of one fastener for the chosen limit state, with the warnings the windows give.</summary>
        public static double K(Call c, double rhoSheet, double rhoWood, string sheet, double thickness, List<Fastener> pins, List<string> notes, out SlipBasis basis)
        {
            SlipFor use; Fastener pin = null;
            use = (SlipFor)Array.IndexOf(Uses, c.Str("stiffness_for")); int kind = Creep.KindOf(sheet), sc = c.Whole("service_class"); double k;
            if (c.Has("kser_N_mm")) k = c.Num("kser_N_mm");
            else
            {
                if (!c.Has("fastener")) throw new Problem("Give fastener (such as \"Nail 2.8x65\") or kser_N_mm."); Fastener f = Pin(c, "fastener", pins); if (!f.Nail && !f.Screw) throw new Problem(f.Id + " is no nail or screw."); pin = f; k = f.Kser(rhoSheet, rhoWood); if (f.Unverified) notes.Add("The list marks " + f.Id + " as not checked yet.");
                if (f.L > 0 && f.L < thickness + 6 * f.D) notes.Add(f.Id + " is short for a sheet of " + Call.F(thickness) + " mm."); double min = (f.D < 5 ? 10 : 12) * f.D * 0.85; if (Math.Min(c.Num("edge_spacing_mm"), c.Num("inside_spacing_mm")) < min) notes.Add("Closer together than EN 1995-1-1 Table 8.2 allows along the grain, " + Call.F(min) + " mm.");
            }
            if (use == SlipFor.Final && double.IsNaN(Creep.Of(kind, sc))) throw new Problem(Creep.Kinds[kind] + " is not allowed in service class " + sc + "."); double was = k; k = AxisVM_plugin.Core.Slip.Of(k, use, Creep.Of(kind, sc), Creep.Of(0, sc));
            basis = new SlipBasis { Pin = pin, OwnK = pin == null ? was : double.NaN, RhoSheet = rhoSheet, RhoWood = rhoWood, SheetKind = kind, ServiceClass = sc, Thickness = thickness, Use = use, Rows = c.Whole("rows"), AtEdges = c.Num("edge_spacing_mm"), Inside = c.Num("inside_spacing_mm"), K = k, Sheet = sheet }; return k;
        }
        public static string Percent(double eta) { return double.IsNaN(eta) ? "open" : (eta * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %"; }
    }

    public sealed class JoistSectionTool : Tool
    {
        public JoistSectionTool()
        {
            Name = "joist_section"; Group = "3. Change the model"; Writes = true; Line = "Give beams or ribs the section and material of a timber I-joist (such as Finnjoist FJI), with its own EI, GA and EA; or list the joists on this PC.";
            Words = "i-joist ijoist finnjoist fji flange web osb lvl section stiffness bending shear timber assign"; Args = new[] { new Arg("joist", Kind.Text, "Name in the table of this PC. Left out: the joists are listed and nothing changes."), Arg.Ids("lines", "lines"), new Arg("service_class", Kind.Whole, "1 or 2; I-joists are not for 3.").Or("1").Between(1, 2), new Arg("shear_deformation", Kind.Flag, "true: beams become ribs, so AxisVM counts shear deformation. Recommended for I-joists.").Or("true"), Arg.DryRun() }.Concat(Arg.Report(null)).ToArray();
            Examples = new[] { new Example("Which joists are there", "{}"), new Example("Give beams 3 to 8 a joist from that list", "{\"joist\": \"<name from the list>\", \"lines\": \"3-8\"}") }; Notes = new[] { "Only joists of the table on this PC and own joists the person built in the window. Never invent one.", "Then run the analysis in AxisVM and use joist_check for the design." };
        }
        public override void Run(Call c)
        {
            if (!c.Has("joist"))
            {
                if (c.Has("report")) throw new Problem("report needs joist: the name of the I-joist.");
                List<Joist> all = JoistTables.Load(); c.Say(Call.Count(all.Count, "joist", "joists") + " in " + JoistTables.Folder + ". Nothing was changed.");
                c.Table(new[] { "joist", "depth mm", "flange mm", "web mm", "EI kNm2", "GA kN" }, all.Select(j => { JoistSectionValues v = JoistSectionValues.Of(j); return new[] { j.Name, Call.F(j.H), Call.F(j.Bf) + " x " + Call.F(j.Hf), Call.F(j.Bw), Call.F(Math.Round(v["EIy"], 1)), Call.F(Math.Round(v["GAz"], 1)) }; }), 200); return;
            }
            Joist joist = Wood.Joist(c, "joist"); List<int> ids = c.Ids("lines"); c.ReportFile(); c.Report(x => JoistSectionReport.Build(joist, c.Whole("service_class"), JoistSectionFunction.PathOf(c.Model), JoistSectionForm.Picture(joist), null)); if (c.Flag("dry_run")) { c.Say("Would give " + joist.Name + " to " + Call.Count(ids.Count, "line", "lines") + ": " + Find.Ranges(ids) + ". Nothing was changed."); return; }
            JoistSectionFunction.Assigned r = JoistSectionFunction.Run(c.Model, joist, ids, c.Whole("service_class"), c.Flag("shear_deformation")); c.Say(joist.Name + " given to " + r.Changed + " of " + Call.Count(ids.Count, "line", "lines") + "."); c.Notes(r.Notes); if (r.Changed > 0) c.Say("Results of an earlier analysis no longer fit the model. The tool \"undo\" takes this back.");
        }
    }

    public sealed class PanelFastenersTool : Tool
    {
        public PanelFastenersTool()
        {
            Name = "panel_fasteners"; Group = "3. Change the model"; Writes = true; Line = "Put the slip of nails or screws between sheets (domains) and joists or studs into the model, as edge hinges and links; can also make the joists.";
            Words = "edge hinge nail screw spacing perimeter internal sheathing osb plywood slip stiffness joist stud panel composite kser"; Args = new[] { Arg.Ids("domains", "domains", "The sheets."), new Arg("lines", Kind.Ids, "Joists or studs that are in the model already. Left out: give joist_spacing_mm and they are made.") { Of = "lines", Default = "none" } }.Concat(Wood.Slip("sheet", "wood")).Concat(new[] {
                new Arg("sheet_width_mm", Kind.Number, "Width of one sheet: the domains are cut at the joints. Left out: every domain is one sheet.").Between(200, 20000), new Arg("joist_spacing_mm", Kind.Number, "Make joists at this distance under the sheets.").Between(50, 5000), new Arg("joist", Kind.Text, "New joists: an I-joist by name."), new Arg("width_mm", Kind.Number, "New joists: width.").Between(10, 1000), new Arg("depth_mm", Kind.Number, "New joists: depth.").Between(20, 3000), new Arg("material", Kind.Text, "Material of the joists or studs, such as C24.").Or("C24"), Arg.Choice("joists_along", "New joists: along the shorter or the longer side of a sheet.", "shorter", "longer").Or("shorter"), new Arg("above", Kind.Flag, "New joists: on the other side of the sheet.").Or("false"), Arg.DryRun("true: only say the stiffness; the model stays as it is.") }).Concat(Arg.Report(null)).ToArray();
            Examples = new[] { new Example("Sheet 1 on joists 3 to 9, nailed", "{\"domains\": \"1\", \"lines\": \"3-9\", \"fastener\": \"Nail 2.8x65\", \"edge_spacing_mm\": 150, \"inside_spacing_mm\": 300}"), new Example("Make joists 45 x 220 at 600 mm under the selected sheets", "{\"fastener\": \"Screw 4.5x60\", \"joist_spacing_mm\": 600, \"width_mm\": 45, \"depth_mm\": 220, \"material\": \"C24\"}") };
            Notes = new[] { "Ask for the fastener and its spacing; do not guess them.", "Use one value of stiffness_for at a time: serviceability for deflection, strength for ULS forces." };
        }
        public override void Run(Call c)
        {
            List<int> sheets = c.Ids("domains"), lines = c.Ids("lines", true); bool make = c.Has("joist_spacing_mm"); if (make && lines.Count > 0) throw new Problem("Give lines or joist_spacing_mm, not both."); if (!make && lines.Count == 0) throw new Problem("Give lines (the joists or studs), or joist_spacing_mm to make them.");
            if (!make && (c.Has("joist") || c.Has("width_mm") || c.Has("depth_mm"))) throw new Problem("joist, width_mm and depth_mm are for new joists: give joist_spacing_mm too.");
            List<TimberMaterial> wood = TimberMaterials.Load(c.App, c.Model); TimberMaterial m = Wood.Material(c, "material", wood); string name = PanelFastenerFunction.MaterialOf(c.Model, sheets[0]); TimberMaterial board = TimberMaterials.Find(wood, name); List<string> notes = new List<string>(); if (board == null) notes.Add("The material \"" + name + "\" of domain " + sheets[0] + " is not in the list, so 600 kg/m3 was taken for the slip.");
            JoistRow row = null; if (make)
            {
                Joist j = c.Has("joist") ? Wood.Joist(c, "joist") : null; if (j == null && (!c.Has("width_mm") || !c.Has("depth_mm"))) throw new Problem("New joists need joist, or width_mm and depth_mm."); row = new JoistRow { Joist = j, Width = j == null ? c.Num("width_mm") : 0, Depth = j == null ? c.Num("depth_mm") : 0, Material = m, Spacing = c.Num("joist_spacing_mm"), AlongShorter = c.Str("joists_along") == "shorter", OtherSide = c.Flag("above"), ServiceClass = c.Whole("service_class") };
            }
            c.ReportFile(); SlipBasis slip; double k = Wood.K(c, board == null ? 600 : board.Rho, m.Rho, name, PanelFastenerFunction.ThicknessOf(c.Model, sheets[0]) * 1000, Fasteners.Load(), notes, out slip), edge = Slip.PerMetre(k, c.Whole("rows"), c.Num("edge_spacing_mm")), inside = Slip.PerMetre(k, c.Whole("rows"), c.Num("inside_spacing_mm"));
            c.Say("One fastener: " + Call.F(Math.Round(k, 1)) + " N/mm (" + c.Str("stiffness_for") + "). At edges " + Call.F(Math.Round(edge)) + ", inside " + Call.F(Math.Round(inside)) + " kN/m per m."); slip.Wood = row != null && row.Joist != null ? "flange of " + row.Joist.Name : m.Name; double wide = c.Has("sheet_width_mm") ? c.Num("sheet_width_mm") : 0;
            List<string> told = notes.ToList(); c.Report(x => PanelFastenerReport.Build(slip, row, sheets.Count, lines.Count, wide, JoistSectionFunction.PathOf(c.Model), PanelFastenerForm.Picture(row == null ? 600 : row.Spacing, slip.AtEdges, slip.Inside, wide), told)); if (c.Flag("dry_run")) { c.Say("Nothing was changed."); c.Notes(notes); return; }
            PanelFastenerFunction.Done r = PanelFastenerFunction.Run(c.Model, sheets, lines, row, edge, inside, wide);
            c.Say("Made " + Call.Count(r.Hinges, "edge hinge", "edge hinges") + " and " + Call.Count(r.Links, "link inside a sheet", "links inside sheets") + (r.Joists > 0 ? ", and " + Call.Count(r.Joists, "new member", "new members") : "") + "."); c.Notes(notes.Concat(r.Notes)); if (r.Hinges + r.Links + r.Joists > 0) c.Say("Results of an earlier analysis no longer fit the model. The tool \"undo\" takes this back.");
        }
    }

    public sealed class WallBraceTool : Tool
    {
        public WallBraceTool()
        {
            Name = "wall_brace"; Group = "3. Change the model"; Writes = true; Line = "Replace a sheathed stud wall by diagonals with the same sway stiffness: sheet, nails or screws and hold-downs.";
            Words = "equivalent brace shear wall racking stud wall hold-down anchor sheathing timber frame diagonal lateral stiffness"; Args = new[] { new Arg("domains", Kind.Ids, "Upright rectangular domains, each one wall.") { Of = "domains", Default = "none" }, new Arg("lines", Kind.Ids, "Or the studs and rails of one wall.") { Of = "lines", Default = "none" }, new Arg("sheet", Kind.Text, "Material of the sheets. Left out: that of the domain."), new Arg("thickness_mm", Kind.Number, "Left out: that of the domain.").Between(1, 200) }.Concat(Wood.Slip("sheet", "stud")).Concat(new[] {
                Arg.Choice("sheathed", "Sheets on one side or both.", "one_side", "both_sides").Or("one_side"), new Arg("sheet_width_mm", Kind.Number, "Width of one sheet.").Or("1200").Between(200, 20000), new Arg("stud_spacing_mm", Kind.Number, "Distance of the studs.").Or("600").Between(50, 5000), new Arg("studs", Kind.Text, "Material of the studs.").Or("C24"),
                new Arg("holddown_kN_mm", Kind.Number, "Stiffness of one hold-down in tension. Or give the three below.").Between(0.01, 1e5), new Arg("holddown_fastener", Kind.Text, "Fastener of the hold-down strap in the stud."), new Arg("holddown_number", Kind.Whole, "How many of them.").Between(1, 200), new Arg("rod_mm", Kind.Number, "Anchor rod diameter, if it counts.").Between(4, 100), new Arg("rod_length_mm", Kind.Number, "Free length of the rod.").Between(1, 10000),
                Arg.Choice("diagonals", "crossed: two with half the stiffness each, for a linear analysis. one: a single one. tension_only: two for a nonlinear analysis.", "crossed", "one", "tension_only").Or("crossed"), Arg.Choice("holddown_in", "Where the hold-down goes: in the diagonals, or as springs under the end studs.", "brace", "springs").Or("brace"),
                new Arg("make_studs", Kind.Flag, "true: make studs and rails around the sheet.").Or("false"), new Arg("stud_width_mm", Kind.Number, "New studs.").Or("45").Between(10, 1000), new Arg("stud_depth_mm", Kind.Number, "New studs.").Or("145").Between(10, 2000), new Arg("remove_sheet", Kind.Flag, "true: delete the domain, so the wall does not count twice.").Or("false"), Arg.DryRun("true: only say the stiffness; the model stays as it is.") }).Concat(Arg.Report("wall")).ToArray();
            Examples = new[] { new Example("Stiffness of wall domain 2, no change", "{\"domains\": \"2\", \"fastener\": \"Nail 2.8x65\", \"holddown_kN_mm\": 10, \"dry_run\": true}"), new Example("Replace it, with new studs", "{\"domains\": \"2\", \"fastener\": \"Nail 2.8x65\", \"holddown_fastener\": \"Nail 4x60 ring\", \"holddown_number\": 12, \"make_studs\": true, \"remove_sheet\": true}") };
            Notes = new[] { "A wall with an opening counts only beside it: every full-height piece is a wall of its own.", "Without a hold-down the wall is taken as held down stiffly; ask the person for it." };
        }
        public override void Run(Call c)
        {
            List<int> domains = c.Ids("domains", true), lines = c.Ids("lines", true); if (domains.Count == 0 && lines.Count == 0) throw new Problem("Give domains (upright walls) or lines (studs and rails of one wall)."); if (domains.Count > 0 && lines.Count > 0) throw new Problem("Give domains or lines, not both.");
            List<string> notes = new List<string>(); List<WallBraceFunction.Found> walls = WallBraceFunction.Find(c.Model, domains, lines, notes); if (walls.Count == 0) throw new Problem("No wall was found. " + string.Join(" ", notes));
            List<TimberMaterial> wood = TimberMaterials.Load(c.App, c.Model); List<Fastener> pins = Fasteners.Load(); TimberMaterial stud = Wood.Material(c, "studs", wood), board = c.Has("sheet") ? Wood.Material(c, "sheet", wood) : TimberMaterials.Find(wood, walls[0].Material); if (board == null) throw new Problem("Give sheet: the material \"" + walls[0].Material + "\" is not a board of the list."); if (!(board.G > 0)) throw new Problem("No shear modulus is known for " + board.Name + ".");
            double t = c.Has("thickness_mm") ? c.Num("thickness_mm") : walls[0].T; if (!(t > 0)) throw new Problem("Give thickness_mm."); c.ReportFile(); SlipBasis slip; double k = Wood.K(c, board.Rho, stud.Rho, board.Name, t, pins, notes, out slip); slip.Wood = stud.Name; SlipFor use = slip.Use; int sc = c.Whole("service_class"); double g = use == SlipFor.Final ? board.G / (1 + Creep.Of(Creep.KindOf(board.Name), sc)) : board.G; if (board.Unverified) notes.Add("The list marks " + board.Name + " as not checked yet.");
            HoldDown foot = new HoldDown(); bool typed = c.Has("holddown_kN_mm"), made = c.Has("holddown_fastener") || c.Has("holddown_number"); if (typed && made) throw new Problem("Give holddown_kN_mm, or holddown_fastener and holddown_number."); if (typed) foot.Tension = c.Num("holddown_kN_mm") * 1000;
            if (made) { if (!c.Has("holddown_fastener") || !c.Has("holddown_number")) throw new Problem("holddown_fastener and holddown_number belong together."); Fastener x = Wood.Pin(c, "holddown_fastener", pins); double d = c.Has("rod_mm") ? c.Num("rod_mm") : 0; if (d > 0 && !c.Has("rod_length_mm")) throw new Problem("rod_mm needs rod_length_mm."); foot = HoldDown.From(x, c.Whole("holddown_number"), stud.Rho, use, sc, d, d > 0 ? c.Num("rod_length_mm") : 0); if (x.Unverified) notes.Add("The list marks " + x.Id + " as not checked yet."); }
            else if (c.Has("rod_mm") || c.Has("rod_length_mm")) throw new Problem("rod_mm and rod_length_mm go with holddown_fastener and holddown_number.");
            StudWall like = new StudWall { SheetWidth = c.Num("sheet_width_mm") / 1000, StudSpacing = c.Num("stud_spacing_mm") / 1000, T = t, G = g, K = k * c.Whole("rows"), AtEdges = c.Num("edge_spacing_mm"), Inside = c.Num("inside_spacing_mm"), Sides = c.Str("sheathed") == "both_sides" ? 2 : 1, Foot = foot }; bool held = typed || made; if (!held) notes.Add("No hold-down was given: the feet are taken as stiff, so the wall is stiffer here than in reality.");
            BraceChoice choice = new BraceChoice { One = c.Str("diagonals") == "one", TensionOnly = c.Str("diagonals") == "tension_only", Foot = !held ? FootIn.Nowhere : c.Str("holddown_in") == "brace" ? FootIn.Brace : FootIn.Springs, Frame = c.Flag("make_studs"), Width = c.Num("stud_width_mm"), Depth = c.Num("stud_depth_mm"), Material = stud, ServiceClass = sc, RemoveSheet = c.Flag("remove_sheet") };
            c.Table(new[] { "wall", "size m", "sheets and fasteners kN/mm", "with hold-downs kN/mm", "part of the sway: fasteners, sheet, hold-downs" }, walls.Select(f => { StudWall w = WallBraceFunction.Sized(like, f); double all = 1 / w.Total; return new[] { f.Name, Call.F(Math.Round(f.B, 3)) + " x " + Call.F(Math.Round(f.H, 3)), Call.F(Math.Round(w.Racking / 1000, 3)), Call.F(Math.Round(w.Total / 1000, 3)), Wood.Percent(w.FromFasteners / all) + ", " + Wood.Percent(w.FromSheet / all) + ", " + Wood.Percent(w.FromFoot / all) }; }), 100);
            List<string> told = notes.ToList(); c.Report(every => WallBraceReport.Build(slip, like, board.G, choice, walls, JoistSectionFunction.PathOf(c.Model), told, every));
            if (c.Flag("dry_run")) { c.Say("Nothing was changed."); c.Notes(notes); return; } WallBraceFunction.Done r = WallBraceFunction.Run(c.Model, walls, like, choice); c.Say("Made " + Call.Count(r.Braces, "diagonal", "diagonals") + ", " + Call.Count(r.Members, "stud or rail", "studs and rails") + " and " + Call.Count(r.Springs, "spring", "springs") + "."); c.Notes(notes.Concat(r.Notes)); c.Say("Results of an earlier analysis no longer fit the model. The tool \"undo\" takes this back.");
        }
    }

    public sealed class JoistCheckTool : Tool
    {
        public JoistCheckTool()
        {
            Name = "joist_check"; Group = "2. Results"; Seconds = 600; Line = "Design check of timber I-joists for all combinations: bending, shear, bearing, lateral buckling and deflection, by their approval (ETA) or EN 1995-1-1:2025."; Words = "i-joist ijoist finnjoist fji eta eurocode 5 check utilisation bearing shear bending timber design uls";
            Args = new[] { Arg.Ids("lines", "lines", "The joists."), Arg.Choice("method", "approval: the resistances of the ETA. eurocode: from flange and web by EN 1995-1-1:2025.", "approval", "eurocode").Or("approval"), new Arg("restraint_mm", Kind.Number, "Distance of the points that hold the compression flange sideways.").Or("300").Between(1, 50000), new Arg("end_bearing_mm", Kind.Number, "Support length at an end.").Or("45").Between(20, 1000), new Arg("inner_bearing_mm", Kind.Number, "Support length at an inner support.").Or("89").Between(20, 1000), new Arg("stiffeners", Kind.Flag, "true: web stiffeners at the supports.").Or("false"), new Arg("gamma_M", Kind.Number, "Partial factor.").Or("1.2").Between(1, 2), new Arg("instant_limit", Kind.Number, "Span / this at once.").Or("300").Between(50, 2000), new Arg("final_limit", Kind.Number, "Span / this in the end.").Or("250").Between(50, 2000), new Arg("detail", Kind.Flag, "true: every check of every span; else the governing one.").Or("false"), new Arg("limit", Kind.Whole, "Rows shown.").Or("60").Between(1, 1000) }.Concat(Arg.Report("span")).ToArray();
            Examples = new[] { new Example("Check joists 3 to 8", "{\"lines\": \"3-8\"}"), new Example("The same by Eurocode, all checks", "{\"lines\": \"3-8\", \"method\": \"eurocode\", \"detail\": true}") }; Notes = new[] { "Needs linear results and joists given by joist_section or the window I-joist section.", "Not checked: web holes, notches, fire, vibration, loads hung from the lower flange." };
        }
        public override void Run(Call c)
        {
            JoistModel j = JoistCheckFunction.Read(c.App, c.Model, c.Ids("lines"), JoistTables.Load()); if (j.Cases.Count > 0 && j.Cases.Values.All(x => x.Load.Role == LoadRole.Ignore)) throw new Problem("No load case is in a permanent or variable load group, so no combination can be made. Put the load cases in load groups in AxisVM."); if (j.Spans.Count == 0) throw new Problem("No I-joist could be checked. " + string.Join(" ", j.Notes)); List<string> notes = new List<string>(j.Notes);
            c.ReportFile(); JoistOptions o = new JoistOptions { Method = c.Str("method") == "approval" ? JoistMethod.Approval : JoistMethod.Eurocode2026, Restraint = c.Num("restraint_mm"), EndLength = c.Num("end_bearing_mm"), InnerLength = c.Num("inner_bearing_mm"), Stiffeners = c.Flag("stiffeners"), GammaM = c.Num("gamma_M"), Instant = c.Num("instant_limit"), Final = c.Num("final_limit") }; List<JoistResult> all = JoistCheckFunction.Check(j, o, notes);
            int over = all.Count(r => r.Eta > 1), open = all.Count(r => r.Open); c.Say(Call.Count(all.Count, "span", "spans") + " by " + c.Str("method") + ": " + over + " over 100 %, " + open + " with checks that could not be done.");
            Func<JoistResult, JoistWorst, string[]> row = (r, w) => new[] { r.Span.Label + " (lines " + Find.Ranges(r.Span.Lines) + ")", r.Span.Joist.Name, w == null ? "-" : w.Row.Name, w == null ? "open" : Wood.Percent(w.Row.Eta), w == null ? "-" : Call.F(Math.Round(w.Row.Ed, 3)) + " / " + Call.F(Math.Round(w.Row.Rd, 3)) + " " + w.Row.Unit, w == null ? "-" : w.Row.Done ? w.Row.Clause : w.Row.Note, w == null ? "-" : w.Combination + ", x = " + Call.F(Math.Round(w.X, 2)) + " m" };
            List<JoistResult> order = all.OrderByDescending(r => double.IsNaN(r.Eta) ? 1e9 : r.Eta).ToList(); c.Table(new[] { "span", "joist", "check", "use", "effect / resistance", "rule", "from" }, c.Flag("detail") ? order.SelectMany(r => r.Rows.Select(w => row(r, w))) : order.Select(r => row(r, r.Governing)), c.Whole("limit"));
            if (!c.Flag("detail")) foreach (string x in all.SelectMany(r => r.Rows.Where(w => !w.Row.Done).Select(w => w.Row.Name + ": " + w.Row.Note)).Distinct().Take(8)) notes.Add("Open: " + x); notes.Add("Not checked: web holes, notches, fire, vibration (see timber_sls), loads hung from the lower flange."); c.Notes(notes); c.Report(every => JoistCheckReport.Build(j, all, o, notes, every));
        }
    }

    public sealed class ConnectionCheckTool : Tool
    {
        private static readonly string[] Kinds = { "inclined_screws", "end_grain", "hanger", "angles", "plate_inside", "on_top", "tenon", "step", "side_by_side", "bolts", "plates", "along", "splice", "splice_plates", "splice_boards", "hold_down" };
        /// <summary>Arguments that go straight into a field of the window with the same rules.</summary>
        private static readonly string[] Fields = { "edition", "V_kN", "N_kN", "side_kN", "declared_side_kN", "square_to_lower", "end2_mm", "next_joint_mm", "joints_in_row", "duration", "width1_mm", "depth1_mm", "material1", "width2_mm", "depth2_mm", "material2", "slope_deg", "skew_deg", "slope2_deg", "service_class", "gamma_M", "fastener", "rows", "columns", "a1_mm", "a2_mm", "a3_mm", "angle_deg", "crossed", "compression_kN", "layout", "reach_mm", "side_by_side", "predrilled", "both_sides", "plates", "plate_steel", "outer_wood_mm", "plate_e1_mm", "plate_e2_mm", "steel_mm", "gap_mm", "declared_kN", "fastener2", "rows2", "columns2", "up2_mm", "side2_mm", "predrilled2", "bearing_mm", "behind_mm", "notch_mm", "notch_to_mm", "tenon_width_mm", "tenon_height_mm", "tenon_length_mm", "below_mm", "step_at", "step_angle_deg", "step_depth_mm", "step_front_mm", "heel_depth_mm", "heel_front_mm", "screw_d_mm", "screw_length_mm", "screw_thread_mm", "screw_core_mm", "screw_head_mm", "screw_fax_N_mm2", "screw_fhead_N_mm2", "screw_ftens_kN", "screw_My_Nm" };

        public ConnectionCheckTool()
        {
            Name = "connection_check"; Group = "2. Results"; Seconds = 300; Line = "Design check of a timber joint by Eurocode 5, second generation or 2004: screws, bolts, nails, steel plates, hangers, tenons, notches, bearing, splices and hold-downs, with forces of the model or own values.";
            Words = "connection joint second generation 2025 2004 step strut sideways screw bolt dowel nail hanger bracket tenon mortise notch bearing splice hold-down spacing predrilled johansen rope effect steel plate rafter ridge";
            Func<string, string, double, double, Arg> n = (name, line, a, b) => new Arg(name, Kind.Number, line).Between(a, b);
            Args = new[]
            {
                Arg.Choice("kind", "inclined_screws: beam hung on another one. end_grain: nails or screws straight into the end. hanger, angles, plate_inside: steel. on_top: resting, bearing and notch. tenon. step: strut in a notch, with screws or a bolt that hold it. side_by_side: crossing members. bolts: 2 to 4 members or more of a node on through bolts. plates: members of a node at any angle on flat steel plates, with moment: beam to post, knee, gusset, truss node. along: two members joined along their length. splice, splice_plates, splice_boards: in line. hold_down: strap on a stud.", Kinds).Need(),
                new Arg("node", Kind.Whole, "Node of the joint: sizes, materials, angles and forces come from the model. Left out: give sizes and forces yourself.").Between(1, 1e7), new Arg("line1", Kind.Whole, "The member that brings the load, if the choice of the tool is wrong.").Between(1, 1e7), new Arg("line2", Kind.Whole, "The member that receives it.").Between(1, 1e7),
                Arg.Choice("member1", "Without a node: what brings the load.", "beam", "post").Or("beam"), Arg.Choice("member2", "Without a node: what receives it.", "beam", "post").Or("beam"),
                n("V_kN", "Own shear force, above 0: the first member presses down on the other.", -1e5, 1e5), n("N_kN", "Own axial force, above 0: tension.", -1e5, 1e5), n("side_kN", "Own force sideways, out of the upright plane through the first member; along: per metre.", -1e5, 1e5), Arg.Choice("edition", "Of EN 1995-1-1. 2025 is the second generation.", "2025", "2004").Or("2025"), Arg.Choice("duration", "Of own forces.", "permanent", "long_term", "medium_term", "short_term", "instantaneous"),
                n("width1_mm", "First member.", 1, 5000), n("depth1_mm", "First member.", 1, 5000), new Arg("material1", Kind.Text, "Such as GL24h."), n("width2_mm", "Receiving member: its thickness along the axis of the first one; step, along: its width.", 1, 5000), n("depth2_mm", "Receiving member: depth of a beam, width of a post.", 1, 5000), new Arg("material2", Kind.Text, "Such as C24."), n("end2_mm", "Receiving member: from the joint to its end, if nearer than its depth.", 1, 1e5), n("next_joint_mm", "Receiving member: to the next joint of the same kind, such as the spacing of joists. Lowers its splitting strength.", 0, 1e5), new Arg("joints_in_row", Kind.Whole, "With next_joint_mm: how many such joints. 2 if left out.").Between(2, 60),
                n("slope_deg", "The first member rises away from the joint.", -75, 75), n("skew_deg", "Turned in plan; 0: square.", -75, 75), n("slope2_deg", "Slope of the receiving member.", -75, 75), new Arg("service_class", Kind.Whole, "4 only in edition 2025: there it is the wettest, as 3 was in 2004.").Between(1, 4), n("gamma_M", "Of connections. As in the window: 1.3.", 1, 2),
                new Arg("fastener", Kind.Text, "From the list, such as \"Screw 8x240\", \"Bolt M16 8.8\", \"Dowel 12 S355\", \"Nail 4x60 ring\"."), new Arg("rows", Kind.Whole, "").Between(1, 60), new Arg("columns", Kind.Whole, "").Between(1, 60), n("a1_mm", "Distance along the grain. Left out: the smallest allowed.", 1, 5000), n("a2_mm", "Distance across.", 1, 5000), n("a3_mm", "Distance to the end.", 1, 5000),
                n("angle_deg", "Angle of the screws to the member.", 30, 90), new Arg("crossed", Kind.Flag, "Crossed pairs of screws."), n("compression_kN", "F_Rk of one screw in compression by its approval.", 0.01, 1e4), Arg.Choice("layout", "along: how the screws stand.", "straight", "inclined", "crossed"), n("reach_mm", "along: length over which the screws act together.", 1, 1e5), new Arg("side_by_side", Kind.Flag, "along: members beside each other instead of on top."),
                new Arg("predrilled", Kind.Flag, ""), new Arg("both_sides", Kind.Flag, "side_by_side: the other member on both sides."), n("steel_mm", "Steel thickness.", 0.1, 200), Arg.Choice("plates", "kind plates: one plate in the middle, two in slots, or one on each side (bolts only).", "middle", "two_middle", "outside"), Arg.Choice("plate_steel", "kind plates.", JointDesign.PlateSteel.Keys.ToArray()), n("outer_wood_mm", "plates two_middle: wood from the outside to a slot.", 1, 1000), n("plate_e1_mm", "kind plates: hole to the edge of the plate, along the member.", 1, 1000), n("plate_e2_mm", "The same across the member.", 1, 1000), n("gap_mm", "Gap between the members.", 0, 500), n("declared_kN", "Design load of hanger, bracket or anchor by its approval.", 0.01, 1e5), n("declared_side_kN", "Steel parts: design load sideways by the approval.", 0.01, 1e5), new Arg("square_to_lower", Kind.Flag, "step: the screws or bolts stand square to the lower member, not to the strut."),
                new Arg("fastener2", Kind.Text, "Steel parts: fastener in the receiving member."), new Arg("rows2", Kind.Whole, "").Between(1, 60), new Arg("columns2", Kind.Whole, "").Between(1, 60), n("up2_mm", "Rows apart.", 1, 5000), n("side2_mm", "Columns apart.", 1, 5000), new Arg("predrilled2", Kind.Flag, ""),
                n("bearing_mm", "on_top: length it rests on.", 1, 5000), n("behind_mm", "on_top: how far it goes on behind the support.", 0, 1e5), n("notch_mm", "on_top: depth of a notch at the lower side.", 0, 5000), n("notch_to_mm", "on_top: reaction to the corner of the notch.", 0, 5000),
                n("tenon_width_mm", "", 1, 5000), n("tenon_height_mm", "", 1, 5000), n("tenon_length_mm", "15 to 60.", 1, 500), n("below_mm", "Cut away below the tenon.", 0, 5000),
                Arg.Choice("step_at", "step: where the notch is.", "front", "heel", "both"), n("step_angle_deg", "step: strut to member.", 1, 90), n("step_depth_mm", "", 1, 1000), n("step_front_mm", "Length in front of the notch.", 1, 1e4), n("heel_depth_mm", "", 1, 1000), n("heel_front_mm", "", 1, 1e4),
                n("screw_d_mm", "Own screw, values of its approval: diameter.", 3, 30), n("screw_length_mm", "", 10, 3000), n("screw_thread_mm", "", 5, 3000), n("screw_core_mm", "Core diameter.", 1, 30), n("screw_head_mm", "", 1, 80), n("screw_fax_N_mm2", "Withdrawal f_ax,k.", 0.1, 100), n("screw_fhead_N_mm2", "Head f_head,k.", 0.1, 200), n("screw_ftens_kN", "Tension f_tens,k.", 0.1, 1000), n("screw_My_Nm", "M_y,Rk.", 0.1, 5000)
            }.Concat(Arg.Report(null)).ToArray();
            Examples = new[] { new Example("Joist hanger at node 12, forces of the model", "{\"kind\": \"hanger\", \"node\": 12}"), new Example("Beam 100 x 240 on a beam with inclined screws, 12 kN", "{\"kind\": \"inclined_screws\", \"width1_mm\": 100, \"depth1_mm\": 240, \"material1\": \"GL24h\", \"width2_mm\": 140, \"depth2_mm\": 320, \"material2\": \"GL24h\", \"V_kN\": 12, \"duration\": \"medium_term\"}"), new Example("Strut in a notch, 40 kN pressure and 1.5 kN sideways", "{\"kind\": \"step\", \"width1_mm\": 120, \"depth1_mm\": 140, \"width2_mm\": 240, \"depth2_mm\": 120, \"N_kN\": -40, \"side_kN\": 1.5, \"step_depth_mm\": 45, \"step_front_mm\": 250}") };
            Notes = new[] { "The answer says by which edition; both give a different result, so name it.", "What is left out gets the start value of the window; the answer lists the joint that was checked.", "\"open\" means a value is missing, mostly one from the approval of the product. Ask the person for it, never fill it in from memory.", "Kind plates checks the steel plates and moments in their plane. Every other kind leaves the plate, moments and torsion open; welds are never checked.", "With bolts and plates all members of the node in one plane are taken." };
        }

        public override void Run(Call c)
        {
            c.ReportFile(); JointKind kind = (JointKind)Enum.Parse(typeof(JointKind), c.Str("kind").Replace("_", ""), true); bool node = c.Has("node"), lines = c.Has("line1"); List<int> ids = new List<int>(); HashSet<int> nodes = new HashSet<int>(); int count = c.Model.Lines.Count;
            foreach (string l in new[] { "line1", "line2" }) if (c.Has(l)) { if (c.Whole(l) > count) throw new Problem("Line " + c.Whole(l) + " does not exist: the model has " + count + " lines."); ids.Add(c.Whole(l)); }
            if (c.Has("line2") && !lines) throw new Problem("line2 needs line1."); if (node) { if (c.Whole("node") > c.Model.Nodes.Count) throw new Problem("Node " + c.Whole("node") + " does not exist: the model has " + c.Model.Nodes.Count + " nodes."); nodes.Add(c.Whole("node")); ids.Clear(); }
            if ((node || lines) && (c.Has("member1") || c.Has("member2"))) throw new Problem("member1 and member2 are for a joint without a node."); if ((kind == JointKind.Bolts || kind == JointKind.Plates) && !node) throw new Problem("Several members on bolts or steel plates need node: the members come from the model."); if ((kind == JointKind.Bolts || kind == JointKind.Plates) && (c.Has("V_kN") || c.Has("N_kN") || c.Has("side_kN"))) throw new Problem("With bolts and plates every member has its own forces, and they come from the model: leave out V_kN, N_kN and side_kN.");
            if (!node && !lines && !c.Has("V_kN") && !c.Has("N_kN") && !c.Has("side_kN")) throw new Problem("Give node to take the forces of the model, or V_kN and N_kN as own design forces.");
            ConnectionModel m; try { m = ConnectionCheckFunction.Read(c.App, c.Model, ids, nodes); } catch (ConnectionLoadExtractorFunction.Stopped s) { throw new Problem(s.Headline + ". " + s.Message); }
            if (m.Joints.Count > 1) throw new Problem("These lines meet at more than one node: give node. " + string.Join(", ", m.Joints.Select(j => j.Key)) + "."); if (m.Joints.Count > 0 && !m.HasForces && !c.Has("V_kN") && !c.Has("N_kN") && !c.Has("side_kN")) throw new Problem("The model has no forces for this joint, and V_kN or N_kN was not given. " + string.Join(" ", m.Notes));
            Dictionary<string, string> given = new Dictionary<string, string>(); foreach (string f in Fields) if (c.Has(f)) { Arg a = Args.First(x => x.Name == f); given[f] = a.Kind == Kind.Flag ? c.Flag(f) ? "true" : "false" : a.Kind == Kind.Number || a.Kind == Kind.Whole ? c.Num(f).ToString("R", CultureInfo.InvariantCulture) : c.Str(f); }
            using (ConnectionCheckForm w = new ConnectionCheckForm(m, TimberMaterials.Load(c.App, c.Model), Fasteners.Load()))
            {
                List<string> unused; try { unused = w.Fill(kind, c.Has("line1") ? c.Whole("line1") : 0, c.Has("line2") ? c.Whole("line2") : 0, c.Str("member1") == "post", c.Str("member2") == "post", given); } catch (ArgumentException ex) { throw new Problem(ex.Message); }
                if (w.Result == null) throw new Problem(w.Outcome); c.Say(w.Outcome); foreach (string l in w.Told()) c.Say(l);
                foreach (bool distance in new[] { false, true })
                {
                    List<string[]> rows = w.Result.Where(x => x.Key.Distance == distance).Select(x => { CheckRow r = x.Key.Row; return new[] { r.Name, distance ? (r.Eta <= 1.0000001 ? "ok" : "too small") : Wood.Percent(r.Eta), Call.F(Math.Round(r.Ed, 3)) + " / " + Call.F(Math.Round(r.Rd, 3)) + (distance ? " mm" : ""), r.Done ? r.Clause : r.Note, x.Value.Name }; }).ToList();
                    if (rows.Count > 0) c.Table(distance ? new[] { "distance", "", "needed / present", "rule", "from" } : new[] { "check", "use", "effect / resistance (kN)", "rule or what is missing", "from" }, rows, 60);
                }
                if (unused.Count > 0) c.Notes(new[] { "Not used by this kind of joint: " + string.Join(", ", unused) + "." }); c.Notes(new[] { w.Said }); c.Report(x => w.Paper(true));
            }
        }
    }

    public sealed class FloorVibrationTool : Tool
    {
        public FloorVibrationTool()
        {
            Name = "floor_vibration"; Group = "2. Results"; Seconds = 900; Line = "Vibration of a floor from walking, from the modes of the whole model: velocity, acceleration and floor performance level by EN 1995-1-1:2025.";
            Words = "vibration walking floor frequency mode shape modal mass velocity acceleration performance level response factor timber clt footfall"; Args = new[] { new Arg("mass_from", Kind.Text, "\"load_cases\": run the vibration analysis with the shares of mass_loads (it makes the combination \"Nextra floor mass\"). Or the name of a load case or combination that has the masses already. Left out, without mass_loads: the vibration results in the model are used."), Arg.MassLoads(), new Arg("lines", Kind.Ids, "Rate only these beams. Lines and domains left out: the whole floor. The modes are always those of the whole model.") { Of = "lines", Default = "none" }, new Arg("domains", Kind.Ids, "Rate only these domains.") { Of = "domains", Default = "none" }, new Arg("modes", Kind.Whole, "Modes to start with; more are calculated when this floor needs them.").Or("20").Between(1, 200), new Arg("own_weight", Kind.Flag, "true: add the mass of the elements; not when self weight is in the load case.").Or("false"), new Arg("height_m", Kind.Number, "Height z of the floor. Left out: the largest floor.").Between(-1000, 10000), new Arg("span_m", Kind.Number, "Span, for how far resonance builds up. Left out: from the floor.").Between(0.5, 100), Arg.Choice("walking_Hz", "1.5: homes, rooms up to 5 m. 2.0: other uses, 5 to 10 m. 2.5: more than 10 m.", "1.5", "2.0", "2.5").Or("1.5"), new Arg("damping_percent", Kind.Number, "2: joists. 2.5: slabs, ribs, concrete. 3 and 4: the same with a floating floor.").Or("2").Between(0.5, 10), new Arg("several_homes", Kind.Flag, "true: a building with several homes; 8 Hz is then the least frequency without resonance.").Or("false"), Arg.Choice("method", "annex_e3: steps with four harmonics, Annex E.3. rfem: the short method of 9.3.2 on the modes, as Dlubal shows it for RFEM 6 (a sine at f1 and one impulse); it also limits the deflection under 1 kN.", "annex_e3", "rfem").Or("annex_e3"), new Arg("all_floors", Kind.Flag, "true: rate all storeys together.").Or("false"), new Arg("under_1kN", Kind.Flag, "true: also the deflection under 1 kN (mm/kN) in the middle of every beam or bay. Without creep. Runs one more analysis, with a load case that is taken away again.").Or("false"), new Arg("points", Kind.Whole, "Worst points shown.").Or("5").Between(1, 100), Arg.Choice("wanted_level", "The report checks this floor performance level; I is the best.", TimberSlsMath.Levels).Or("V") }.Concat(Arg.Report(null)).ToArray();
            Examples = new[] { new Example("Which loads and floors are there, and the results so far", "{}"), new Example("Run the vibration analysis and rate the floor", "{\"mass_loads\": [\"G\", \"Q: 10\"], \"walking_Hz\": \"1.5\", \"damping_percent\": 2}") };
            Notes = new[] { "Running the analysis writes vibration results into the model; it changes no member.", "Walker and receiver stand at the same point.", "The floor needs a mesh, or points along its joists." };
        }
        public override void Run(Call c)
        {
            FloorModel f = FloorVibrationFunction.Read(c.Model, c.Ids("lines", true), c.Ids("domains", true)); if (f.Levels.Count == 0) throw new Problem("The model has no level domains, beams or ribs with three points or more."); ModeSet s;
            FloorLevel level = f.Levels[0]; bool part = c.Ids("lines", true).Count + c.Ids("domains", true).Count > 0; if (part && level.Name.Length == 0) throw new Problem("None of these lines or domains is a level beam, rib or meshed slab."); if (part && c.Has("height_m") && Math.Abs(level.Height - c.Num("height_m")) > 0.3) throw new Problem("These lines or domains lie at " + Call.F(Math.Round(level.Height, 2)) + " m, not at " + Call.F(c.Num("height_m")) + " m."); if (!part && c.Has("height_m")) { level = f.Levels.Where(l => !l.All).OrderBy(l => Math.Abs(l.Height - c.Num("height_m"))).First(); if (Math.Abs(level.Height - c.Num("height_m")) > 0.3) throw new Problem("No floor at " + Call.F(c.Num("height_m")) + " m. Floors: " + string.Join("; ", f.Levels) + "."); }
            if (c.Flag("all_floors")) { if (part || c.Has("height_m")) throw new Problem("all_floors goes without height_m, lines and domains."); level = f.Levels.FirstOrDefault(l => l.All) ?? level; }
            WalkInput w = new WalkInput { Zeta = c.Num("damping_percent") / 100, Fw = double.Parse(c.Str("walking_Hz"), CultureInfo.InvariantCulture), Span = c.Has("span_m") ? c.Num("span_m") : level.Span, Simple = c.Str("method") == "rfem" };
            bool named = c.Has("mass_from") && c.Str("mass_from").Trim().ToLowerInvariant().Replace(" ", "_") != "load_cases", ticked = !named && (c.Has("mass_loads") || c.Has("mass_from")); if ((named || ticked) && Registry.ReadOnly) throw new Problem("This runs a vibration analysis in the model, and this server is read-only (NEXTRA_MODE=ask). Without mass_loads and mass_from the results in the model are used."); if (c.Has("mass_loads") && named) throw new Problem("mass_loads goes with mass_from \"load_cases\"."); c.ReportFile(); int want8 = Array.IndexOf(TimberSlsMath.Levels, c.Str("wanted_level")); List<KeyValuePair<int, double>> under = new List<KeyValuePair<int, double>>();
            if (ticked) { c.Shares("mass_loads", f.Shares); c.Say("Masses: " + MassShare.Tell(f.Shares) + "."); s = f.Enough(f.Weigh(), c.Whole("modes"), c.Flag("own_weight"), level, w); }
            else if (c.Has("mass_from"))
            {
                string want = c.Str("mass_from").Trim(); List<KeyValuePair<string, int>> hit = f.Masses.Where(x => string.Equals(x.Key.Substring(x.Key.IndexOf(" case ") > 0 ? "Load case ".Length : "Combination ".Length), want, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Key, want, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hit.Count != 1) throw new Problem((hit.Count == 0 ? "No load case or combination \"" : "More than one load has the name \"") + want + "\". Choose: " + string.Join(", ", f.Masses.Select(x => x.Key)) + "."); s = f.Enough(hit[0].Value, c.Whole("modes"), c.Flag("own_weight"), level, w);
            }
            else { s = f.Sets.LastOrDefault(); if (s == null) { c.Say("The model has no vibration results yet. Give mass_loads to calculate them. The usual shares here: " + MassShare.Tell(f.Shares) + ". Or mass_from with one of these: " + string.Join(", ", f.Masses.Select(x => x.Key)) + ". Floors: " + string.Join("; ", f.Levels) + "."); c.Notes(f.Notes); return; } }
            bool homes = c.Flag("several_homes"); FloorRating q = f.Rate(s, level, w, homes); List<FloorMode> modes = q.Modes; if (modes.Count == 0) throw new Problem("No mode of \"" + s.Name + "\" moves the floor at " + Call.F(level.Height) + " m."); double f1 = q.Lowest, last = s.F.Max(), needs = q.Needs;
            WalkResult[] at = q.At; double v = at.Max(x => x.V), a = at.Max(x => x.A); int all = q.Level.Max();
            c.Say((level.Name.Length > 0 ? "The chosen part of the floor" : "Floor") + (level.All ? ", all storeys: level " : " at z = " + Call.F(Math.Round(level.Height, 2)) + " m: level ") + Name8(all) + ". f1 " + Call.F(Math.Round(f1, 2)) + " Hz, " + (f1 < 4 * w.Fw ? "resonant walking counts" : f1 < 8 ? "resonance counts for levels I and II and with several homes" : "too high for resonance") + "; largest velocity " + Call.F(Math.Round(v * 1000, 3)) + " mm/s rms, acceleration " + Call.F(Math.Round(a, 4)) + " m/s2 rms. Masses from " + s.Name + ", " + Call.F(Math.Round(s.TotalMass)) + " kg in all. Span " + Call.F(Math.Round(w.Span, 2)) + " m, " + (c.Has("span_m") ? "as given." : "taken from the model; span_m changes it."));
            c.Table(new[] { "mode", "Hz", "modal mass kg" }, modes.Select((m, i) => new[] { q.Numbers[i].ToString(), Call.F(Math.Round(m.F, 3)), Call.F(Math.Round(m.Mass / Math.Pow(m.Shape.Max(x => Math.Abs(x)), 2))) }), 12, "they count as well");
            c.Table(new[] { "worst points: node", "x, y m", "velocity mm/s", "acceleration m/s2", "level" }, Enumerable.Range(0, at.Length).OrderByDescending(i => q.Level[i]).ThenByDescending(i => at[i].V).Take(c.Whole("points")).Select(i => { var p = f.Points[level.Points[i]]; return new[] { (level.Points[i] + 1).ToString(), Call.F(Math.Round(p.X, 2)) + ", " + Call.F(Math.Round(p.Y, 2)), Call.F(Math.Round(at[i].V * 1000, 3)), Call.F(Math.Round(at[i].A, 4)), Name8(q.Level[i]) }; }), 100);
            if (c.Flag("under_1kN"))
            {
                if (Registry.ReadOnly) throw new Problem("under_1kN runs an analysis with load cases of its own, and this server is read-only."); List<int> spots = f.Spots(level, modes, 40).Select(i => level.Points[i]).ToList(); double[] mm = f.Push(spots); under = spots.Select((x, i) => new KeyValuePair<int, double>(level.Points.IndexOf(x), mm[i])).OrderByDescending(x => x.Value).ToList(); double most = mm.Max(); int stiff = FloorModes.Stiff(most, w.Span);
                c.Say("Under 1 kN: " + Call.F(Math.Round(most, 3)) + " mm/kN at node " + (spots[Array.IndexOf(mm, most)] + 1) + ", the largest. " + (w.Simple ? "That allows level " + Name8(stiff) + ", so the floor reaches level " + Name8(Math.Max(all, stiff)) + " in all." : "For information: Annex E.3 has no limit for it."));
                c.Table(new[] { "1 kN at node", "x, y, z m", "mm/kN" }, Enumerable.Range(0, mm.Length).OrderByDescending(i => mm[i]).Take(c.Whole("points")).Select(i => new[] { (spots[i] + 1).ToString(), Call.F(Math.Round(f.Points[spots[i]].X, 2)) + ", " + Call.F(Math.Round(f.Points[spots[i]].Y, 2)) + ", " + Call.F(Math.Round(f.Points[spots[i]].Z, 2)), Call.F(Math.Round(mm[i], 3)) }), 100);
            }
            else if (w.Simple) c.Say("The deflection under 1 kN is not checked; this method limits it. Give under_1kN: true.");
            List<string> notes = new List<string>(f.Notes); string heavy = f.OwnWeight(s); if (heavy.Length > 0) notes.Insert(0, heavy.Replace("\"own weight\"", "own_weight").Replace("add the own weight", "give own_weight: true")); if (q.Still > 0) notes.Add("No mode moves " + Call.Count(q.Still, "part", "parts") + " of this floor: held everywhere, or more modes are needed."); if (last < needs && !s.Complete) notes.Add("The modes end at " + last.ToString("0.0", CultureInfo.InvariantCulture) + " Hz, but count up to " + needs.ToString("0.0", CultureInfo.InvariantCulture) + " Hz: calculate more modes."); notes.Add("Level I is the best. Usual (EN 1995-1-1:2025 Table 9.2, standard): several homes IV or V, one home V, office III. Premium: several homes I to III, one home I to IV, office I or II. Walker and receiver stand at the same point."); c.Notes(notes); c.Report(x => FloorVibrationReport.Build(f, s, level, w, q, want8, homes, q.Worst, under, notes.Take(notes.Count - 1), null));
        }
        private static string Name8(int level) { return level < 0 ? "not rated" : level < TimberSlsMath.Levels.Length ? TimberSlsMath.Levels[level] : "none"; }
    }
}
