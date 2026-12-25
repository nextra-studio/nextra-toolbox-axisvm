using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Ui;

namespace Nextra.Assistant.Tools
{
    public sealed class OneWayPanels : Tool
    {
        public OneWayPanels()
        {
            Name = "one_way_panels"; Group = "3. Change the model"; Writes = true; Line = "Make load panels that span one way: from load panels that exist (their loads move along), or in bays between beams.";
            Words = "one-way one way spanning load panel slab deck direction span strip convert bays joists";
            Args = new[]
            {
                new Arg("panels", Kind.Ids, "Load panels to convert: numbers, \"all\" or \"selected\".") { Of = "panels" }, new Arg("lines", Kind.Ids, "Or: the lines around the bays; lines that touch are one bay.") { Of = "lines" },
                Arg.Choice("span", "Direction. direction_1 follows the first side, direction_2 the other.", "short", "long", "direction_1", "direction_2").Or("short"),
                new Arg("edge_strip_mm", Kind.Number, "Also give the beams along the span this strip of load. 0: none.").Or("0").Between(0, 100000), new Arg("angle_deg", Kind.Number, "Sides that bend less than this are one side.").Or("5").Between(0, 44), Arg.DryRun()
            };
            Examples = new[] { new Example("Convert the load panels 1 and 2, across the short span", "{\"panels\": [1, 2]}"), new Example("Fill the bay between four beams", "{\"lines\": [3, 4, 8, 9], \"span\": \"long\", \"dry_run\": true}") };
            Notes = new[] { "Give panels or lines, not both; with neither it takes what is selected in AxisVM.", "Panel numbers change: the old panels are gone. Ask for them again with find." };
        }

        public override void Run(Call c)
        {
            if (c.Has("panels") && c.Has("lines")) throw new Problem("Give panels or lines, not both.");
            IAxisVMModel m = c.Model; List<int> uids = new List<int>(); List<List<ResolvedLine>> bays = new List<List<ResolvedLine>>();
            if (c.Has("lines")) bays = OneWayPanelBuilder.GroupByConnectivity(OneWayLoadPanelLogic.Resolve(m, c.Ids("lines")));
            else
            {
                List<int> ids = c.Has("panels") ? c.Ids("panels") : Model3.Selected(m, "panels");
                if (ids.Count == 0) { List<int> sel = Model3.Selected(m, "lines"); if (sel.Count == 0) throw new Problem("Give panels or lines; nothing is selected in AxisVM either."); bays = OneWayPanelBuilder.GroupByConnectivity(OneWayLoadPanelLogic.Resolve(m, sel)); }
                uids = ids.Select(i => m.LoadPanels.get_UID(i)).ToList();
            }
            OneWayPanelOptions o = new OneWayPanelOptions { SpanningDirection = new[] { "short", "direction_1", "direction_2", "long" }.ToList().IndexOf(c.Str("span")), NoSpacing = c.Num("edge_strip_mm") <= 0, EdgeSpacingMm = c.Num("edge_strip_mm"), AngleToleranceDeg = c.Num("angle_deg") };
            string wrong = o.Validate(); if (wrong != null) throw new Problem(wrong);
            if (c.Flag("dry_run"))
            {
                OneWayPreview p = uids.Count > 0 ? OneWayLoadPanelLogic.PreviewPanels(m, uids, o, new Scene3()) : OneWayLoadPanelLogic.PreviewLines(m, bays, o, new Scene3());
                int all = uids.Count > 0 ? uids.Count : bays.Count; c.Say("Would " + (uids.Count > 0 ? "convert " + Call.Count(all, "load panel", "load panels") : "fill " + Call.Count(all, "bay", "bays")) + "; " + p.Problems.Count + " cannot be used. Nothing was changed.");
                c.Say("Lines that would carry the load: " + Find.Ranges(p.Scene.Bars.Where(b => b.Colour == Scene3.Blue).Select(b => b.Id).Distinct())); c.Notes(p.Problems); return;
            }
            OneWayLoadPanelLogic.RunStats r = OneWayLoadPanelLogic.Run(m, uids, bays, o);
            c.Say("Made " + Call.Count(r.PanelsCreated, "one-way panel", "one-way panels") + " from " + r.Done + " of " + r.Targets + (uids.Count > 0 ? " load panels" : " bays") + ". Loads moved along: " + r.LoadsApplied + (r.LoadsLost > 0 ? ", LOST: " + r.LoadsLost : "") + ".");
            c.Say("New panel numbers: " + Find.Ranges(r.PanelUids.Select(u => m.LoadPanels.get_IndexOfUID(u)).Where(i => i > 0))); c.Notes(r.Notes);
        }
    }

    public sealed class LoadPanels : Tool
    {
        private static readonly string[] Names = { "panels_to_domains", "domains_to_panels", "split", "merge" };
        public LoadPanels()
        {
            Name = "load_panels"; Group = "3. Change the model"; Writes = true; Line = "Turn load panels into domains (slabs) or domains into load panels, split load panels along lines, or merge panels that touch. Loads move along.";
            Words = "load panel domain slab convert split cut merge join tools surface";
            Args = new[]
            {
                Arg.Choice("operation", "What to do.", Names).Need(), Arg.Ids("panels", "panels", "For all but domains_to_panels."), Arg.Ids("domains", "domains", "For domains_to_panels."),
                new Arg("lines", Kind.Ids, "For split: the lines that cut from edge to edge.") { Of = "lines", Default = "selected" }, new Arg("keep_original", Kind.Flag, "For the two conversions.").Or("false"), Arg.DryRun("true: only check what would be used.")
            };
            Examples = new[] { new Example("A slab from load panel 3", "{\"operation\": \"panels_to_domains\", \"panels\": [3]}"), new Example("Cut panel 1 along lines 12 and 13", "{\"operation\": \"split\", \"panels\": [1], \"lines\": [12, 13]}"), new Example("One panel out of 1, 2 and 3", "{\"operation\": \"merge\", \"panels\": \"1-3\"}") };
            Notes = new[] { "A new domain is a shell of 200 mm in the first concrete of the model (else the first material); set the real thickness afterwards.", "Panel and domain numbers change. Ask for them again with find." };
        }

        public override void Run(Call c)
        {
            IAxisVMModel m = c.Model; string op = c.Str("operation"); bool toPanels = op == "domains_to_panels", split = op == "split";
            if (toPanels && c.Has("panels")) throw new Problem("domains_to_panels takes domains, not panels."); if (!toPanels && c.Has("domains")) throw new Problem(op + " takes panels, not domains.");
            List<int> panels = toPanels ? new List<int>() : c.Ids("panels"), domains = toPanels ? c.Ids("domains") : new List<int>(), lines = split ? c.Ids("lines") : new List<int>(); string name; int material = LoadPanelOps.FindDefaultMaterial(m, out name);
            if (op == "merge" && panels.Count < 2) throw new Problem("Merging needs two or more panels."); if (op == "panels_to_domains" && material <= 0) throw new Problem("The model has no material for the new domain. Add one in AxisVM first.");
            if (c.Flag("dry_run")) { c.Say("Would use " + (toPanels ? "domains " + Find.Ranges(domains) : "panels " + Find.Ranges(panels)) + (split ? " and lines " + Find.Ranges(lines) : "") + (op == "panels_to_domains" ? "; new domains: shell, 200 mm, " + name : "") + ". Nothing was changed."); return; }
            LoadPanelOperation what = toPanels ? LoadPanelOperation.DomainToPanel : split ? LoadPanelOperation.SplitPanelByLines : op == "merge" ? LoadPanelOperation.MergePanels : LoadPanelOperation.PanelToDomain;
            LoadPanelOpResult r = LoadPanelToolsLogic.Run(m, what, panels.Select(i => m.LoadPanels.get_UID(i)).ToList(), domains, lines.Select(i => m.Lines.get_UID(i)).ToList(), material, !c.Flag("keep_original"));
            c.Say(r.Converted == 0 ? "Nothing was changed." : "Done with " + r.Converted + (toPanels ? " domains" : " panels") + ": " + Math.Max(r.PiecesCreated, r.Created.Count) + " new, " + r.Deleted + " removed, " + r.LoadsCopied + " loads moved along.");
            if (r.Created.Count > 0) c.Say("New " + (what == LoadPanelOperation.PanelToDomain ? "domain" : "panel") + " numbers: " + Find.Ranges(what == LoadPanelOperation.PanelToDomain ? r.Created : r.Created.Select(u => m.LoadPanels.get_IndexOfUID(u)).Where(i => i > 0)));
            c.Notes(r.Notes);
        }
    }
}
